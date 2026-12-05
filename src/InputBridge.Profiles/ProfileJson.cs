using System.Text.Json;
using System.Text.Json.Serialization;

namespace InputBridge.Profiles;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)]
[JsonSerializable(typeof(Profile))]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class ProfileJsonContext : JsonSerializerContext;

/// <summary>Profile (de)serialization. Profiles are data only: no scripts, no commands, no remote loading.</summary>
public static class ProfileJson
{
    public static string Serialize(Profile profile) =>
        JsonSerializer.Serialize(profile, ProfileJsonContext.Default.Profile);

    /// <exception cref="InvalidDataException">The text is not a valid profile.</exception>
    public static Profile Deserialize(string json)
    {
        try
        {
            var profile = JsonSerializer.Deserialize(json, ProfileJsonContext.Default.Profile)
                ?? throw new InvalidDataException("Profile file is empty.");
            return ProfileMigrator.Migrate(profile);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Profile JSON is invalid: {ex.Message}", ex);
        }
    }

    /// <summary>Deep copy via JSON round-trip.</summary>
    public static Profile Clone(Profile profile) => Deserialize(Serialize(profile));

    public static string SerializeSettings(AppSettings settings) =>
        JsonSerializer.Serialize(settings, ProfileJsonContext.Default.AppSettings);

    public static AppSettings DeserializeSettings(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, ProfileJsonContext.Default.AppSettings) ?? new AppSettings();
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Settings JSON is invalid: {ex.Message}", ex);
        }
    }
}

/// <summary>Upgrades older profile files. Refuses files from newer builds.</summary>
public static class ProfileMigrator
{
    public static Profile Migrate(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.SchemaVersion > Profile.CurrentSchemaVersion)
        {
            throw new InvalidDataException(
                $"Profile schema {profile.SchemaVersion} is newer than this build supports ({Profile.CurrentSchemaVersion}).");
        }

        if (profile.SchemaVersion < 1)
        {
            // v0 (pre-release drafts) had the same shape; only the version stamp changes.
            profile.SchemaVersion = 1;
        }

        return profile;
    }
}

public enum CloseBehavior
{
    MinimizeToTray,
    Exit,
}

/// <summary>Application-level settings (not part of any profile).</summary>
public sealed class AppSettings
{
    public string? ActiveProfileId { get; set; }

    /// <summary>What the window's close button does.</summary>
    public CloseBehavior CloseBehavior { get; set; } = CloseBehavior.MinimizeToTray;

    /// <summary>Minimizing the window hides it to the tray instead of the taskbar.</summary>
    public bool MinimizeToTray { get; set; } = true;

    /// <summary>UI visualization refresh rate (independent of the controller report rate).</summary>
    public int UiRefreshHz { get; set; } = 30;
}
