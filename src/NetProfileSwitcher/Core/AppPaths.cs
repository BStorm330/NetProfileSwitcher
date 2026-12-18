namespace NetProfileSwitcher.Core;

/// <summary>
/// Portable by default: data files live next to the .exe. If that folder can't be written
/// (read-only USB stick, locked-down folder) they go to %APPDATA%\NetProfileSwitcher instead.
/// </summary>
public static class AppPaths
{
    public const string AppName = "NetProfile Switcher";
    public const string AppFolderName = "NetProfileSwitcher";

    public static string ExePath { get; } = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "NetProfileSwitcher.exe");
    public static string ExeDirectory { get; } = Path.GetDirectoryName(ExePath) ?? AppContext.BaseDirectory;

    private static string? _dataDir;
    public static string DataDirectory => _dataDir ??= ResolveDataDirectory();

    public static string ProfilesFile => Path.Combine(DataDirectory, "profiles.json");
    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    /// <summary>Lets tests point storage at a temp folder.</summary>
    internal static void OverrideDataDirectory(string dir) => _dataDir = dir;

    private static string ResolveDataDirectory()
    {
        if (File.Exists(Path.Combine(ExeDirectory, "profiles.json")) || CanWrite(ExeDirectory))
            return ExeDirectory;
        var fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppFolderName);
        Directory.CreateDirectory(fallback);
        return fallback;
    }

    private static bool CanWrite(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, $".write-test-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    public static string SafeFileName(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        var s = new string(name.Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim();
        return s.Length == 0 ? "profile" : s;
    }
}
