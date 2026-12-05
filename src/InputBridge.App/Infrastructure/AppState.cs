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
            var saved = loaded.FirstOrDefault(p => p.Id == builtIn.Id);
            if (saved is not null && saved.DefaultsRevision < builtIn.DefaultsRevision)
            {
                // Newer built-in defaults: keep the old file as a backup, load the new layout.
                Store.Backup(saved);
                loaded.Remove(saved);
                saved = null;
                UpgradedProfiles.Add(builtIn.Name);
            }

            if (saved is null)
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

    /// <summary>Built-in profiles replaced by newer defaults at start-up (old files were backed up).</summary>
    public List<string> UpgradedProfiles { get; } = [];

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

    /// <summary>
    /// Assigns <paramref name="key"/> to <paramref name="action"/> in <paramref name="layer"/>: a plain
    /// binding (no modifiers, fixed mode) for that action is re-keyed, otherwise one is added.
    /// </summary>
    public static void SetKey(MappingLayer layer, ControllerAction action, string key)
    {
        ArgumentNullException.ThrowIfNull(layer);
        var existing = layer.Bindings.FirstOrDefault(b => b.Action == action && b.Modifiers.Count == 0 && b.Mode == AnalogMode.Fixed);
        if (existing is not null)
        {
            existing.Input = key;
        }
        else
        {
            layer.Bindings.Add(new Binding { Input = key, Action = action });
        }
    }

    /// <summary>Replaces the working profile with its built-in defaults (or the generic layout for custom profiles), keeping id and name.</summary>
    public void ResetProfileToDefaults()
    {
        var current = Working;
        var builtIn = DefaultProfiles.ById(current.Id);
        var fresh = builtIn ?? DefaultProfiles.Generic();
        fresh.Id = current.Id;
        if (builtIn is null)
        {
            fresh.Name = current.Name;
        }

        var index = Profiles.IndexOf(current);
        if (index >= 0)
        {
            Profiles[index] = fresh;
        }

        SwitchProfile(fresh);
    }

    /// <summary>
    /// Restores one layer (matched by name) from the defaults of this profile. Returns false when
    /// the defaults have no layer with that name.
    /// </summary>
    public bool ResetLayerToDefaults(int layerIndex)
    {
        if (layerIndex < 0 || layerIndex >= Working.Layers.Count)
        {
            return false;
        }

        var defaults = DefaultProfiles.ById(Working.Id) ?? DefaultProfiles.Generic();
        var name = Working.Layers[layerIndex].Name;
        var match = defaults.Layers.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? (layerIndex == 0 ? defaults.Layers[0] : null);
        if (match is null)
        {
            return false;
        }

        Working.Layers[layerIndex] = match;
        return true;
    }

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
