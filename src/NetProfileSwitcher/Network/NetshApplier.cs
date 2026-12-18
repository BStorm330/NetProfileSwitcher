using System.Text;

namespace NetProfileSwitcher.Network;

using NetProfileSwitcher.Core;

public sealed record NetCommand(string FileName, IReadOnlyList<string> Args, bool IgnoreFailure = false)
{
    public string Display => Path.GetFileNameWithoutExtension(FileName) + " " + string.Join(" ", Args);
}

public sealed record ApplyResult(bool Success, string Message, string Details);

/// <summary>
/// Applies a profile with netsh. Adapters are addressed by interface index (not name), so names with
/// spaces, brackets or non-English characters can't break the command. Success is decided by reading
/// back what Windows saved, not by parsing netsh's (localized) text output.
/// </summary>
public static class NetshApplier
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(60);

    public static List<NetCommand> BuildCommands(Profile p, int index, AdapterService.SavedConfig? current)
    {
        var netsh = ProcessRunner.SystemTool("netsh.exe");
        var i = index.ToString();
        var cmds = new List<NetCommand>();

        if (p.IpDhcp)
        {
            // Remove an old static default gateway first; otherwise it can linger next to the DHCP one.
            if (current is { Dhcp: false })
                foreach (var gw in current.Gateways)
                    cmds.Add(new NetCommand(netsh, new[] { "interface", "ipv4", "delete", "route", "prefix=0.0.0.0/0", $"interface={i}", $"nexthop={gw}" }, IgnoreFailure: true));
            cmds.Add(new NetCommand(netsh, new[] { "interface", "ipv4", "set", "address", $"name={i}", "source=dhcp" }));
        }
        else
        {
            var args = new List<string> { "interface", "ipv4", "set", "address", $"name={i}", "source=static", $"address={p.IpAddress}", $"mask={p.SubnetMask}" };
            args.Add(p.Gateway.Length > 0 ? $"gateway={p.Gateway}" : "gateway=none");
            cmds.Add(new NetCommand(netsh, args));
        }

        if (p.IpDhcp && p.DnsDhcp)
        {
            cmds.Add(new NetCommand(netsh, new[] { "interface", "ipv4", "set", "dnsservers", $"name={i}", "source=dhcp" }));
        }
        else if (p.DnsPrimary.Length > 0)
        {
            cmds.Add(new NetCommand(netsh, new[] { "interface", "ipv4", "set", "dnsservers", $"name={i}", "source=static", $"address={p.DnsPrimary}", "register=primary", "validate=no" }));
            if (p.DnsSecondary.Length > 0)
                cmds.Add(new NetCommand(netsh, new[] { "interface", "ipv4", "add", "dnsservers", $"name={i}", $"address={p.DnsSecondary}", "index=2", "validate=no" }));
        }
        else
        {
            cmds.Add(new NetCommand(netsh, new[] { "interface", "ipv4", "set", "dnsservers", $"name={i}", "source=static", "address=none", "register=primary" }));
        }
        return cmds;
    }

    public static ApplyResult Apply(Profile profile, AdapterInfo adapter, Action<string>? log = null)
    {
        var p = profile.Clone();
        p.Normalize();
        var (errors, _) = p.Validate();
        if (errors.Count > 0) return new ApplyResult(false, string.Join(Environment.NewLine, errors), "");

        log?.Invoke($"Applying \"{p.Name}\" to \"{adapter.Name}\" (interface {adapter.Index})");
        var before = AdapterService.ReadSavedConfig(adapter.Id);
        var details = new StringBuilder();
        var failures = new List<string>();

        foreach (var cmd in BuildCommands(p, adapter.Index, before))
        {
            log?.Invoke("> " + cmd.Display);
            details.AppendLine("> " + cmd.Display);
            var r = ProcessRunner.Run(cmd.FileName, cmd.Args, CommandTimeout);
            var outText = r.TimedOut ? "(timed out)" : r.Output;
            if (outText.Length > 0) { log?.Invoke("  " + outText.Replace("\n", "\n  ")); details.AppendLine(outText); }
            if (!r.Succeeded && !cmd.IgnoreFailure) failures.Add($"{cmd.Display}{Environment.NewLine}{outText}");
        }

        var mismatch = Verify(p, adapter.Id);
        if (mismatch == null)
        {
            var note = failures.Count > 0 ? " (netsh reported a warning, but the settings are in place)" : "";
            log?.Invoke($"Done: settings confirmed{note}.");
            return new ApplyResult(true, $"Applied \"{p.Name}\" to {adapter.Name}{note}.", details.ToString());
        }

        log?.Invoke("Check failed: " + mismatch);
        var msg = failures.Count > 0
            ? $"Windows rejected part of the change.{Environment.NewLine}{Environment.NewLine}{string.Join(Environment.NewLine + Environment.NewLine, failures)}"
            : $"The settings didn't stick: {mismatch}";
        return new ApplyResult(false, msg, details.ToString());
    }

    /// <summary>Returns null when the saved adapter settings match the profile, or a description of the first difference.</summary>
    internal static string? Verify(Profile p, string adapterId)
    {
        string? problem = "couldn't read the adapter's settings back";
        for (int attempt = 0; attempt < 5; attempt++)
        {
            if (attempt > 0) Thread.Sleep(400);
            var s = AdapterService.ReadSavedConfig(adapterId);
            if (s == null) continue;
            problem = Compare(p, s);
            if (problem == null) return null;
        }
        return problem;
    }

    internal static string? Compare(Profile p, AdapterService.SavedConfig s)
    {
        if (p.IpDhcp)
        {
            if (!s.Dhcp) return "the adapter is still set to a static IP";
        }
        else
        {
            if (s.Dhcp) return "the adapter is still set to DHCP";
            int at = s.Ips.FindIndex(ip => ip == p.IpAddress);
            if (at < 0) return $"IP address {p.IpAddress} isn't set";
            if (at < s.Masks.Count && s.Masks[at] != p.SubnetMask) return $"subnet mask is {s.Masks[at]}, expected {p.SubnetMask}";
            if (p.Gateway.Length == 0 && s.Gateways.Count > 0) return $"gateway {string.Join(", ", s.Gateways)} is still set";
            if (p.Gateway.Length > 0 && !s.Gateways.Contains(p.Gateway)) return $"gateway {p.Gateway} isn't set";
        }

        var wantDns = p.IpDhcp && p.DnsDhcp ? new List<string>() : new[] { p.DnsPrimary, p.DnsSecondary }.Where(d => d.Length > 0).ToList();
        if (!wantDns.SequenceEqual(s.DnsServers))
            return wantDns.Count == 0
                ? $"DNS is still set to {string.Join(", ", s.DnsServers)}"
                : $"DNS servers are \"{string.Join(", ", s.DnsServers)}\", expected \"{string.Join(", ", wantDns)}\"";
        return null;
    }
}
