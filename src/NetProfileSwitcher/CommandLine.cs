using NetProfileSwitcher.Core;
using NetProfileSwitcher.Network;

namespace NetProfileSwitcher;

/// <summary>
/// NetProfileSwitcher.exe --apply "Profile name" [--adapter "Ethernet 2"] [--quiet]
/// Applies a profile without opening the window (used by desktop shortcuts).
/// /set-config "Profile name" is accepted too, so old Simple IP Config shortcuts keep working
/// once you point them at this exe.
/// </summary>
internal static class CommandLine
{
    public const string Usage =
        "Usage:\n" +
        "  NetProfileSwitcher.exe                    open the window\n" +
        "  NetProfileSwitcher.exe --tray             start hidden in the tray\n" +
        "  NetProfileSwitcher.exe --apply \"Name\"     apply a saved profile and exit\n" +
        "        [--adapter \"Ethernet 2\"]   override the profile's adapter\n" +
        "        [--quiet]                  no notification on success";

    public static bool TryHandle(string[] args, out int exitCode)
    {
        exitCode = 0;
        if (args.Length == 0) return false;

        if (Has(args, "--help", "-h", "/?"))
        {
            MessageBox.Show(Usage, AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return true;
        }

        var profileName = Value(args, "--apply", "-a", "/set-config", "-set-config");
        if (profileName == null)
        {
            if (Has(args, "--apply", "-a", "/set-config", "-set-config"))
            {
                MessageBox.Show("Missing profile name.\n\n" + Usage, AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                exitCode = 2;
                return true;
            }
            return false; // normal launch (maybe --tray / --updated)
        }

        exitCode = ApplyFromCommandLine(profileName, Value(args, "--adapter"), Has(args, "--quiet", "-q"));
        return true;
    }

    private static int ApplyFromCommandLine(string profileName, string? adapterOverride, bool quiet)
    {
        List<Profile> profiles;
        try { profiles = ProfileStore.LoadProfiles(); }
        catch (Exception ex) { return Fail($"Couldn't read {AppPaths.ProfilesFile}:\n{ex.Message}"); }

        var profile = profiles.FirstOrDefault(p => p.Name.Equals(profileName, StringComparison.OrdinalIgnoreCase));
        if (profile == null) return Fail($"No profile named \"{profileName}\" in {AppPaths.ProfilesFile}.");

        var adapterName = adapterOverride ?? profile.AdapterName;
        if (string.IsNullOrWhiteSpace(adapterName))
            return Fail($"Profile \"{profile.Name}\" isn't tied to an adapter. Add --adapter \"Ethernet\" to the shortcut, or tick \"Remember adapter\" on the profile.");

        var adapter = AdapterService.Find(adapterName);
        if (adapter == null) return Fail($"Adapter \"{adapterName}\" wasn't found on this PC. It may be unplugged (USB adapters), disabled, or named differently.");

        if (!Elevation.IsAdministrator) return Fail("Applying settings needs administrator rights.");

        var result = NetshApplier.Apply(profile, adapter);
        if (!result.Success) return Fail(result.Message);
        if (!quiet) Notify.ShowAndWait(result.Message, ToolTipIcon.Info);
        return 0;
    }

    private static int Fail(string message)
    {
        MessageBox.Show(message, AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
        return 1;
    }

    private static bool Has(string[] args, params string[] names) =>
        args.Any(a => names.Contains(a, StringComparer.OrdinalIgnoreCase));

    private static string? Value(string[] args, params string[] names)
    {
        for (int i = 0; i < args.Length - 1; i++)
            if (names.Contains(args[i], StringComparer.OrdinalIgnoreCase)) return args[i + 1];
        return null;
    }
}

internal static class Elevation
{
    public static bool IsAdministrator
    {
        get
        {
            using var id = System.Security.Principal.WindowsIdentity.GetCurrent();
            return new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
    }
}

/// <summary>Shows a Windows notification from a process that has no window, then waits so it is seen.</summary>
internal static class Notify
{
    public static void ShowAndWait(string text, ToolTipIcon icon, int milliseconds = 4000)
    {
        using var tray = new NotifyIcon { Icon = AppIcon.Get(), Visible = true, Text = AppPaths.AppName };
        tray.ShowBalloonTip(milliseconds, AppPaths.AppName, text, icon);
        var until = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < until)
        {
            Application.DoEvents();
            Thread.Sleep(50);
        }
        tray.Visible = false;
    }
}

internal static class AppIcon
{
    private static Icon? _icon;

    public static Icon Get()
    {
        if (_icon != null) return _icon;
        using var s = typeof(AppIcon).Assembly.GetManifestResourceStream("app.ico");
        _icon = s != null ? new Icon(s) : SystemIcons.Application;
        return _icon;
    }

    public static Icon Get(int size)
    {
        using var s = typeof(AppIcon).Assembly.GetManifestResourceStream("app.ico");
        return s != null ? new Icon(s, size, size) : SystemIcons.Application;
    }
}
