using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace NetProfileSwitcher.Network;

public sealed record ProcessResult(int ExitCode, string Output, bool TimedOut)
{
    public bool Succeeded => ExitCode == 0 && !TimedOut;
}

public static class ProcessRunner
{
    [DllImport("kernel32.dll")]
    private static extern uint GetOEMCP();

    private static Encoding? _oem;

    /// <summary>Console tools like netsh/ipconfig print in the OEM code page, not UTF-8.</summary>
    private static Encoding OemEncoding
    {
        get
        {
            if (_oem != null) return _oem;
            try
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                _oem = Encoding.GetEncoding((int)GetOEMCP());
            }
            catch { _oem = Encoding.UTF8; }
            return _oem;
        }
    }

    /// <summary>Full path in System32 so a same-named program elsewhere on PATH can't be picked up instead.</summary>
    public static string SystemTool(string exe) => Path.Combine(Environment.SystemDirectory, exe);

    public static ProcessResult Run(string fileName, IEnumerable<string> args, TimeSpan timeout)
    {
        var psi = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = OemEncoding,
            StandardErrorEncoding = OemEncoding,
            WorkingDirectory = Environment.SystemDirectory,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var p = new Process { StartInfo = psi };
        var output = new StringBuilder();
        p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        if (!p.WaitForExit(timeout))
        {
            try { p.Kill(entireProcessTree: true); } catch { }
            return new ProcessResult(-1, output.ToString().Trim(), TimedOut: true);
        }
        p.WaitForExit(); // flush async output
        return new ProcessResult(p.ExitCode, output.ToString().Trim(), TimedOut: false);
    }
}
