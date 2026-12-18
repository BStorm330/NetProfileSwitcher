using NetProfileSwitcher.Core;
using NetProfileSwitcher.UI;
using NetProfileSwitcher.Update;

namespace NetProfileSwitcher;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowCrash(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ShowCrash(e.ExceptionObject as Exception);

        Updater.CleanupAfterUpdate();

        if (CommandLine.TryHandle(args, out int exitCode)) return exitCode;

        bool justUpdated = args.Contains("--updated", StringComparer.OrdinalIgnoreCase);
        using var instance = SingleInstance.TryAcquire(justUpdated ? TimeSpan.FromSeconds(15) : TimeSpan.Zero);
        if (instance == null)
        {
            SingleInstance.SignalExisting(); // bring the already-open window to the front
            return 0;
        }

        bool startInTray = args.Contains("--tray", StringComparer.OrdinalIgnoreCase);
        Application.Run(new MainForm(instance, startInTray, justUpdated));
        return 0;
    }

    private static void ShowCrash(Exception? ex)
    {
        MessageBox.Show(
            "Something went wrong:\n\n" + (ex?.Message ?? "Unknown error") + "\n\nDetails:\n" + ex,
            AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
