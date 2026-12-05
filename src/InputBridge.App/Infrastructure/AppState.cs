using System.Collections.ObjectModel;
using InputBridge.Backend.ViGEm;
using InputBridge.Controllers;
using InputBridge.Profiles;

namespace InputBridge.App.Infrastructure;

/// <summary>
/// Shared application state: profiles on disk, the profile being edited, and the engine.
/// The UI edits <see cref="Working"/> in place; <see cref="Sync"/> (called ~2×/s) validates,
/// applies and saves it when it changed. Invalid edits are never applied.
/// </summary>
public sealed class AppState : IDisposable
{
    private string _lastAppliedJson = string.Empty;

    public AppState(string dataRoot)
    {
        Store = new ProfileStore(dataRoot);
        Settings = Store.LoadSettings();
        var loaded = Store.LoadAll();
        foreach (var builtIn in DefaultProfiles.All())
        {
            if (loaded.All(p => p.Id != builtIn.Id))
            {
                Store.Save(builtIn);
                loaded.Add(builtIn);
            }
        }

        Profiles = new ObservableCollection<Profile>(loaded.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase));
        Working = Profiles.FirstOrDefault(p => p.Id == Settings.ActiveProfileId)
            ?? Profiles.FirstOrDefault(p => p.Id == DefaultProfiles.GtaSixId)
            ?? Profiles[0];

        if (ProfileValidator.Validate(Working).Count > 0)
        {
            Working = DefaultProfiles.Generic();
        }

        Backend = new ViGEmBackend();
        Engine = new BridgeEngine(Backend);
        Engine.Start(ProfileJson.Clone(Working));
        _lastAppliedJson = ProfileJson.Serialize(Working);
    }

    public event EventHandler? ProfileSwitched;

    public event EventHandler? ValidationChanged;

    public ProfileStore Store { get; }

    public AppSettings Settings { get; }

    public ObservableCollection<Profile> Profiles { get; }

    public Profile Working { get; private set; }

    public ViGEmBackend Backend { get; }

    public BridgeEngine Engine { get; }

    public IReadOnlyList<string> Errors { get; private set; } = [];

    public void SwitchProfile(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Working = profile;
        Settings.ActiveProfileId = profile.Id;
        Store.SaveSettings(Settings);
        _lastAppliedJson = string.Empty;
        Sync();
        ProfileSwitched?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Applies and saves the working profile if it changed. Returns true when applied.</summary>
    public bool Sync()
    {
        var json = ProfileJson.Serialize(Working);
        if (json == _lastAppliedJson)
        {
            return false;
        }

        var errors = ProfileValidator.Validate(Working);
        if (errors.Count > 0)
        {
            SetErrors(errors);
            return false;
        }

        try
        {
            Engine.ApplyProfile(ProfileJson.Deserialize(json));
            Store.Save(Working);
            _lastAppliedJson = json;
            SetErrors([]);
            return true;
        }
        catch (ArgumentException ex)
        {
            SetErrors([ex.Message]);
            return false;
        }
    }

    public void SaveSettings() => Store.SaveSettings(Settings);

    public void Dispose()
    {
        Engine.Dispose();
        Backend.Dispose();
    }

    private void SetErrors(IReadOnlyList<string> errors)
    {
        if (errors.SequenceEqual(Errors))
        {
            return;
        }

        Errors = errors;
        ValidationChanged?.Invoke(this, EventArgs.Empty);
    }
}
