using InputBridge.Core.Input;
using InputBridge.Mapping;
using InputBridge.Profiles;

namespace InputBridge.UnitTests;

public sealed class ProfileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "anykbtops-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void Built_in_profiles_are_valid_and_compile()
    {
        foreach (var profile in DefaultProfiles.All())
        {
            Assert.Empty(ProfileValidator.Validate(profile));
            _ = new MappingEngine(profile);
        }
    }

    [Fact]
    public void Gta_profile_has_the_seven_specified_layers()
    {
        var names = DefaultProfiles.GtaSix().Layers.Select(l => l.Name).ToList();
        Assert.Equal(
            ["On Foot", "Aiming", "Sniper Aiming", "Driving", "Mini-Games", "Menu Navigation", "Fine Trigger"],
            names);
    }

    [Fact]
    public void Focus_combo_is_shown_as_one_label()
    {
        // CapsLock presses L3 and R3 together; both are plain fixed bindings on one key.
        var bindings = DefaultProfiles.GtaSix().Layers[0].Bindings.Where(b => b.Input == "CapsLock").Select(b => b.Action).Order().ToList();
        Assert.Equal([ControllerAction.L3, ControllerAction.R3], bindings);
    }

    [Fact]
    public void Gta_modes_use_the_top_number_row()
    {
        var keys = DefaultProfiles.GtaSix().Layers.Where(l => l.SelectKey is not null).ToDictionary(l => l.SelectKey!, l => l.Name);
        Assert.Equal("On Foot", keys["1"]);
        Assert.Equal("Driving", keys["2"]);
        Assert.Equal("Sniper Aiming", keys["3"]);
        Assert.Equal("Mini-Games", keys["4"]);
        Assert.Equal("Menu Navigation", keys["5"]);
        Assert.DoesNotContain(DefaultProfiles.GtaSix().Layers[0].Bindings, b => b.Input is "1" or "2" or "3" or "4" or "5");
    }

    [Fact]
    public void Json_round_trip_preserves_profile()
    {
        var original = DefaultProfiles.GtaSix();
        var json = ProfileJson.Serialize(original);
        var copy = ProfileJson.Deserialize(json);
        Assert.Equal(json, ProfileJson.Serialize(copy));
        Assert.Contains("\"schemaVersion\": 1", json, StringComparison.Ordinal);
        Assert.Contains("\"action\": \"R2\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Injected_keyboard_input_is_opt_in()
    {
        Assert.All(DefaultProfiles.All(), p => Assert.False(p.Capture.AcceptInjectedKeyboard));

        // Profiles saved before the option existed must stay off as well.
        var profile = DefaultProfiles.Generic();
        profile.Capture.AcceptInjectedKeyboard = true;
        var json = ProfileJson.Serialize(profile);
        Assert.True(ProfileJson.Deserialize(json).Capture.AcceptInjectedKeyboard);
        var old = System.Text.RegularExpressions.Regex.Replace(json, ",\\s*\"acceptInjectedKeyboard\": true", string.Empty);
        Assert.DoesNotContain("acceptInjectedKeyboard", old, StringComparison.Ordinal);
        Assert.False(ProfileJson.Deserialize(old).Capture.AcceptInjectedKeyboard);
    }

    [Fact]
    public void Newer_schema_is_refused()
    {
        var json = ProfileJson.Serialize(DefaultProfiles.Generic()).Replace("\"schemaVersion\": 1", "\"schemaVersion\": 99", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => ProfileJson.Deserialize(json));
    }

    [Fact]
    public void Old_schema_is_migrated()
    {
        var json = ProfileJson.Serialize(DefaultProfiles.Generic()).Replace("\"schemaVersion\": 1", "\"schemaVersion\": 0", StringComparison.Ordinal);
        Assert.Equal(1, ProfileJson.Deserialize(json).SchemaVersion);
    }

    [Fact]
    public void Garbage_is_reported_not_thrown_as_json_exception()
    {
        Assert.Throws<InvalidDataException>(() => ProfileJson.Deserialize("{ not json"));
    }

    [Fact]
    public void Store_saves_atomically_and_reloads()
    {
        var store = new ProfileStore(_dir);
        var profile = DefaultProfiles.Generic();
        store.Save(profile);
        profile.Name = "changed";
        store.Save(profile);

        var loaded = store.LoadAll();
        Assert.Single(loaded);
        Assert.Equal("changed", loaded[0].Name);
        Assert.Empty(Directory.GetFiles(store.ProfilesDirectory, "*.tmp"));
    }

    [Fact]
    public void Corrupt_profile_is_quarantined_and_skipped()
    {
        var store = new ProfileStore(_dir);
        store.Save(DefaultProfiles.Generic());
        File.WriteAllText(Path.Combine(store.ProfilesDirectory, "broken.json"), "{{{");

        var loaded = store.LoadAll();

        Assert.Single(loaded);
        Assert.Single(store.LoadWarnings);
        Assert.False(File.Exists(Path.Combine(store.ProfilesDirectory, "broken.json")));
    }

    [Fact]
    public void Settings_round_trip()
    {
        var store = new ProfileStore(_dir);
        store.SaveSettings(new AppSettings { ActiveProfileId = "x", CloseBehavior = CloseBehavior.Exit, UiRefreshHz = 60 });
        var settings = store.LoadSettings();
        Assert.Equal("x", settings.ActiveProfileId);
        Assert.Equal(CloseBehavior.Exit, settings.CloseBehavior);
        Assert.Equal(60, settings.UiRefreshHz);
    }

    [Theory]
    [InlineData("F8", true)]
    [InlineData("Ctrl+Alt+F12", true)]
    [InlineData("ctrl + shift + P", true)]
    [InlineData("Ctrl+Alt", false)]
    [InlineData("MouseLeft", false)]
    [InlineData("F8+F9", false)]
    [InlineData("", false)]
    public void Hotkey_parsing(string text, bool valid) => Assert.Equal(valid, Hotkey.TryParse(text, out _));

    [Fact]
    public void Validator_catches_common_mistakes()
    {
        var profile = DefaultProfiles.Generic();
        profile.UpdateRateHz = 333;
        profile.Layers[0].HoldKey = "Q";
        profile.Layers[0].Bindings.Add(new Binding { Input = "W", Action = ControllerAction.Cross, Mode = AnalogMode.Incremental });
        profile.Hotkeys.EmergencyRelease = "";
        var errors = ProfileValidator.Validate(profile);
        Assert.Contains(errors, e => e.Contains("Update rate", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("base layer", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("L2/R2", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("Emergency", StringComparison.Ordinal));
    }

    [Fact]
    public void Analyzer_reports_unmapped_and_conflicts()
    {
        var profile = DefaultProfiles.Generic();
        profile.Layers[0].Bindings.RemoveAll(b => b.Action == ControllerAction.R3);
        profile.Layers[0].Bindings.Add(new Binding { Input = "Space", Action = ControllerAction.Cross });
        var warnings = ProfileAnalyzer.Analyze(profile);
        Assert.Contains(warnings, w => w.Message.Contains("R3", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Message.Contains("more than once", StringComparison.Ordinal));
    }

    [Fact]
    public void Key_names_round_trip()
    {
        foreach (var name in KeyNames.AllNames)
        {
            Assert.True(KeyNames.TryParse(name, out var key));
            Assert.Equal(name, KeyNames.GetName(key));
        }

        Assert.False(KeyNames.TryParse("NoSuchKey", out _));
    }
}
