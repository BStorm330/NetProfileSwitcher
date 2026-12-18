using System.Diagnostics;

namespace NetProfileSwitcher.Network;

/// <summary>Release/renew/flush and other one-off helpers.</summary>
public static class NetTools
{
    public static ProcessResult Release(string adapterName) =>
        ProcessRunner.Run(ProcessRunner.SystemTool("ipconfig.exe"), new[] { "/release", adapterName }, TimeSpan.FromSeconds(60));

    public static ProcessResult Renew(string adapterName) =>
        ProcessRunner.Run(ProcessRunner.SystemTool("ipconfig.exe"), new[] { "/renew", adapterName }, TimeSpan.FromSeconds(90));

    public static ProcessResult FlushDns() =>
        ProcessRunner.Run(ProcessRunner.SystemTool("ipconfig.exe"), new[] { "/flushdns" }, TimeSpan.FromSeconds(30));

    public static void OpenNetworkConnections() =>
        Process.Start(new ProcessStartInfo(ProcessRunner.SystemTool("control.exe"), "ncpa.cpl") { UseShellExecute = true });
}
