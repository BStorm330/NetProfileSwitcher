using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NetProfileSwitcher.Core;

/// <summary>JSON file layout used for profiles.json and for JSON exports.</summary>
public sealed class ProfileDocument
{
    public string Format { get; set; } = ProfileStore.FormatName;
    public int FormatVersion { get; set; } = 1;
    public string? AppVersion { get; set; }
    public DateTime? ExportedUtc { get; set; }
    public string? ComputerName { get; set; }
    public List<Profile> Profiles { get; set; } = new();
}

public static class ProfileStore
{
    public const string FormatName = "NetProfileSwitcher";

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static List<Profile> LoadProfiles(string? path = null)
    {
        path ??= AppPaths.ProfilesFile;
        if (!File.Exists(path)) return new List<Profile>();
        var doc = JsonSerializer.Deserialize<ProfileDocument>(File.ReadAllText(path, Encoding.UTF8), JsonOptions);
        var list = doc?.Profiles ?? new List<Profile>();
        foreach (var p in list) p.Normalize();
        return list;
    }

    public static void SaveProfiles(IEnumerable<Profile> profiles, string? path = null)
    {
        path ??= AppPaths.ProfilesFile;
        var doc = new ProfileDocument { AppVersion = AppInfo.VersionString, Profiles = profiles.ToList() };
        WriteAtomic(path, JsonSerializer.Serialize(doc, JsonOptions), keepBackup: true);
    }

    public static AppSettings LoadSettings(string? path = null)
    {
        path ??= AppPaths.SettingsFile;
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path, Encoding.UTF8), JsonOptions) ?? new AppSettings();
        }
        catch { /* a broken settings file just means defaults */ }
        return new AppSettings();
    }

    public static void SaveSettings(AppSettings settings, string? path = null)
    {
        path ??= AppPaths.SettingsFile;
        WriteAtomic(path, JsonSerializer.Serialize(settings, JsonOptions), keepBackup: false);
    }

    /// <summary>Writes to a temp file then swaps it in, so a crash mid-write never leaves a half-written file.</summary>
    internal static void WriteAtomic(string path, string content, bool keepBackup)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, content, new UTF8Encoding(false));
        if (File.Exists(path))
            File.Replace(tmp, path, keepBackup ? path + ".bak" : null, ignoreMetadataErrors: true);
        else
            File.Move(tmp, path);
    }

    /// <summary>Returns name, or name (2), name (3)... so it doesn't clash with existing names.</summary>
    public static string UniqueName(string name, IEnumerable<string> existing)
    {
        var set = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
        if (!set.Contains(name)) return name;
        var baseName = System.Text.RegularExpressions.Regex.Replace(name, @"\s\(\d+\)$", "");
        for (int i = 2; ; i++)
        {
            var candidate = $"{baseName} ({i})";
            if (!set.Contains(candidate)) return candidate;
        }
    }
}
