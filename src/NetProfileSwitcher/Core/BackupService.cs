namespace NetProfileSwitcher.Core;

/// <summary>
/// After every change, writes a full copy of the profiles to a folder of the user's choice.
/// Point it at a OneDrive / Google Drive / Dropbox folder and you get an off-PC backup with no
/// account setup in this app. The file name includes the PC name so several PCs can share one folder.
/// </summary>
public static class BackupService
{
    public static string BackupFileName(string format) =>
        $"NetProfileSwitcher-{AppPaths.SafeFileName(Environment.MachineName)}.{(format == "json" ? "json" : "csv")}";

    /// <summary>Returns the path written, or null when backup is turned off.</summary>
    public static string? Write(AppSettings settings, IReadOnlyCollection<Profile> profiles)
    {
        if (string.IsNullOrWhiteSpace(settings.BackupFolder)) return null;
        Directory.CreateDirectory(settings.BackupFolder);
        var path = Path.Combine(settings.BackupFolder, BackupFileName(settings.BackupFormat));
        var tmp = path + ".tmp";
        bool json = settings.BackupFormat == "json";
        var content = json ? ProfileExchange.ToJson(profiles) : CsvFormat.Write(profiles);
        File.WriteAllText(tmp, content, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: !json));
        File.Move(tmp, path, overwrite: true);
        return path;
    }

    /// <summary>Suggests a backup folder inside OneDrive if OneDrive is set up on this PC.</summary>
    public static string? SuggestCloudFolder()
    {
        foreach (var v in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
        {
            var root = Environment.GetEnvironmentVariable(v);
            if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(root))
                return Path.Combine(root, "NetProfile Switcher Backups");
        }
        return null;
    }
}
