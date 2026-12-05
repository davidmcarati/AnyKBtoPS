namespace InputBridge.Profiles;

/// <summary>
/// Stores profiles as one JSON file each in a local folder. Writes are atomic (temp file + replace),
/// corrupted files are moved aside instead of crashing the app, and nothing is ever loaded from
/// the network.
/// </summary>
public sealed class ProfileStore
{
    private const string SettingsFileName = "settings.json";

    public ProfileStore(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        RootDirectory = rootDirectory;
        ProfilesDirectory = Path.Combine(rootDirectory, "profiles");
        Directory.CreateDirectory(ProfilesDirectory);
    }

    public string RootDirectory { get; }

    public string ProfilesDirectory { get; }

    /// <summary>Problems found while loading (corrupt files etc.), for diagnostics.</summary>
    public List<string> LoadWarnings { get; } = [];

    /// <summary>
    /// Portable mode: a "data" folder next to the executable when it is writable, otherwise
    /// %LOCALAPPDATA%\AnyKBtoPS.
    /// </summary>
    public static string DefaultRoot(string appDirectory)
    {
        var portable = Path.Combine(appDirectory, "data");
        try
        {
            Directory.CreateDirectory(portable);
            var probe = Path.Combine(portable, ".write-test");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return portable;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnyKBtoPS");
        }
    }

    public List<Profile> LoadAll()
    {
        LoadWarnings.Clear();
        var result = new List<Profile>();
        foreach (var file in Directory.EnumerateFiles(ProfilesDirectory, "*.json").Order(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var profile = ProfileJson.Deserialize(File.ReadAllText(file));
                if (result.Any(p => p.Id == profile.Id))
                {
                    profile.Id = Guid.NewGuid().ToString("N");
                }

                result.Add(profile);
            }
            catch (InvalidDataException ex)
            {
                QuarantineCorrupt(file, ex.Message);
            }
        }

        return result;
    }

    public void Save(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        profile.SchemaVersion = Profile.CurrentSchemaVersion;
        WriteAtomic(PathFor(profile), ProfileJson.Serialize(profile));
    }

    /// <summary>Moves a profile file aside as "*.backup-&lt;time&gt;.json.bak" (kept, never loaded).</summary>
    public void Backup(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var path = PathFor(profile);
        if (File.Exists(path))
        {
            File.Move(path, Path.ChangeExtension(path, null) + $".backup-{DateTime.Now:yyyyMMdd-HHmmss}.json.bak", overwrite: true);
        }
    }

    public void Delete(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var path = PathFor(profile);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <summary>Reads a profile from any file, giving it a fresh id so it cannot overwrite an existing one.</summary>
    public static Profile Import(string path)
    {
        var profile = ProfileJson.Deserialize(File.ReadAllText(path));
        profile.Id = Guid.NewGuid().ToString("N");
        return profile;
    }

    public static void Export(Profile profile, string path) => WriteAtomic(path, ProfileJson.Serialize(profile));

    public AppSettings LoadSettings()
    {
        var path = Path.Combine(RootDirectory, SettingsFileName);
        if (!File.Exists(path))
        {
            return new AppSettings();
        }

        try
        {
            return ProfileJson.DeserializeSettings(File.ReadAllText(path));
        }
        catch (InvalidDataException ex)
        {
            QuarantineCorrupt(path, ex.Message);
            return new AppSettings();
        }
    }

    public void SaveSettings(AppSettings settings) =>
        WriteAtomic(Path.Combine(RootDirectory, SettingsFileName), ProfileJson.SerializeSettings(settings));

    /// <summary>Write to a temp file in the same folder, then atomically replace the target.</summary>
    public static void WriteAtomic(string path, string content)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        File.WriteAllText(temp, content);
        try
        {
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    private string PathFor(Profile profile)
    {
        var safeId = string.Concat(profile.Id.Where(char.IsAsciiLetterOrDigit));
        if (safeId.Length == 0)
        {
            safeId = Guid.NewGuid().ToString("N");
            profile.Id = safeId;
        }

        return Path.Combine(ProfilesDirectory, safeId + ".json");
    }

    private void QuarantineCorrupt(string file, string reason)
    {
        var aside = file + $".corrupt-{DateTime.UtcNow:yyyyMMddHHmmss}";
        try
        {
            File.Move(file, aside, overwrite: true);
            LoadWarnings.Add($"{Path.GetFileName(file)} was invalid and was moved to {Path.GetFileName(aside)}: {reason}");
        }
        catch (IOException)
        {
            LoadWarnings.Add($"{Path.GetFileName(file)} is invalid and was skipped: {reason}");
        }
    }
}
