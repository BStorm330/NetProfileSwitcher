namespace NetProfileSwitcher.Core;

public sealed class AppSettings
{
    public bool MinimizeToTray { get; set; }
    public bool CloseToTray { get; set; }
    public bool ShowVirtualAdapters { get; set; }
    public bool CheckForUpdatesOnStartup { get; set; } = true;
    public bool ConfirmBeforeApply { get; set; }

    /// <summary>Folder that receives an automatic copy of all profiles after every change (e.g. a OneDrive folder). Empty = off.</summary>
    public string BackupFolder { get; set; } = "";
    /// <summary>"csv" or "json".</summary>
    public string BackupFormat { get; set; } = "csv";

    public string LastAdapterName { get; set; } = "";
    public string LastProfileName { get; set; } = "";
    public int WindowX { get; set; } = int.MinValue;
    public int WindowY { get; set; } = int.MinValue;
    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }
    public int SplitterDistance { get; set; }
    public DateTime LastUpdateCheckUtc { get; set; }
}
