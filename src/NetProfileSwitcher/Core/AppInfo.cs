using System.Reflection;

namespace NetProfileSwitcher.Core;

public static class AppInfo
{
    public static Version Version { get; } = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
    public static string VersionString => $"{Version.Major}.{Version.Minor}.{Version.Build}";

    /// <summary>"owner/repo" on GitHub, set by UpdateRepository in the .csproj.</summary>
    public static string UpdateRepository { get; } =
        Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "UpdateRepository")?.Value ?? "";

    public static string ProjectUrl => $"https://github.com/{UpdateRepository}";
}
