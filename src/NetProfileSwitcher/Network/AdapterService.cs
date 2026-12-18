using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;

namespace NetProfileSwitcher.Network;

/// <summary>Lists adapters and reads their IPv4 settings (live values, or saved values from the registry when unplugged).</summary>
public static class AdapterService
{
    private const string TcpipInterfaces = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\";

    private static readonly string[] VirtualHints =
    {
        "virtual", "hyper-v", "vmware", "virtualbox", "vbox", "bluetooth", "wi-fi direct", "wan miniport",
        "kernel debug", "teredo", "isatap", "loopback", "tap-windows", "wintun", "wireguard", "npcap", "pseudo",
        "zerotier", "tailscale", "docker", "wsl", "vethernet",
    };

    public static List<AdapterInfo> GetAdapters(bool includeVirtual)
    {
        var list = new List<AdapterInfo>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            if (!nic.Supports(NetworkInterfaceComponent.IPv4)) continue;
            var info = Read(nic);
            if (info == null) continue;
            if (info.IsVirtual && !includeVirtual) continue;
            list.Add(info);
        }
        // Connected physical adapters first, then by name.
        return list.OrderBy(a => a.IsUp ? 0 : 1).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static AdapterInfo? Find(string name, bool includeVirtual = true) =>
        GetAdapters(includeVirtual).FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static AdapterInfo? Read(NetworkInterface nic)
    {
        IPInterfaceProperties props;
        IPv4InterfaceProperties? v4;
        try
        {
            props = nic.GetIPProperties();
            v4 = props.GetIPv4Properties();
        }
        catch (NetworkInformationException) { return null; }
        if (v4 == null) return null;

        using var reg = Registry.LocalMachine.OpenSubKey(TcpipInterfaces + nic.Id);
        bool regDhcp = (reg?.GetValue("EnableDHCP") as int? ?? (v4.IsDhcpEnabled ? 1 : 0)) == 1;
        var staticDns = SplitList(reg?.GetValue("NameServer") as string);

        var v4Unicast = props.UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork).ToList();
        // An unplugged adapter showing only a 169.254.x.x placeholder has nothing useful live; use saved settings.
        if (nic.OperationalStatus != OperationalStatus.Up && v4Unicast.All(u => IsApipa(u.Address))) v4Unicast.Clear();
        var addresses = v4Unicast.Select(u => (u.Address.ToString(), u.IPv4Mask?.ToString() ?? "")).ToList();
        var gateways = props.GatewayAddresses.Select(g => g.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any)).Select(a => a.ToString()).ToList();
        var dns = props.DnsAddresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()).ToList();
        string dhcpServer = "";
        try { dhcpServer = props.DhcpServerAddresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork)?.ToString() ?? ""; } catch { }

        bool fromSaved = false;
        if (addresses.Count == 0 && reg != null)
        {
            // Unplugged adapters report no live address; show what is saved instead.
            fromSaved = true;
            if (regDhcp)
            {
                gateways = new List<string>();
            }
            else
            {
                var ips = reg.GetValue("IPAddress") as string[] ?? Array.Empty<string>();
                var masks = reg.GetValue("SubnetMask") as string[] ?? Array.Empty<string>();
                for (int i = 0; i < ips.Length; i++)
                    if (ips[i] is { Length: > 0 } ip && ip != "0.0.0.0") addresses.Add((ip, i < masks.Length ? masks[i] : ""));
                gateways = (reg.GetValue("DefaultGateway") as string[] ?? Array.Empty<string>()).Where(g => g.Length > 0).ToList();
            }
            if (dns.Count == 0) dns = staticDns;
        }

        var desc = nic.Description ?? "";
        string mac = "";
        try
        {
            var bytes = nic.GetPhysicalAddress().GetAddressBytes();
            mac = string.Join("-", bytes.Select(b => b.ToString("X2")));
        }
        catch { }

        long speed = 0;
        try { speed = nic.OperationalStatus == OperationalStatus.Up ? nic.Speed : 0; } catch { }

        return new AdapterInfo
        {
            Name = nic.Name,
            Description = desc,
            Id = nic.Id,
            Index = v4.Index,
            Status = nic.OperationalStatus,
            Type = nic.NetworkInterfaceType,
            Mac = mac,
            SpeedBps = speed,
            IsVirtual = IsVirtualAdapter(nic.Name, desc),
            IpDhcp = regDhcp,
            DnsDhcp = staticDns.Count == 0,
            Addresses = addresses,
            Gateways = gateways,
            DnsServers = dns,
            DhcpServer = regDhcp ? dhcpServer : "",
            FromSavedConfig = fromSaved,
        };
    }

    /// <summary>The saved (persistent) settings straight from the registry, used to double-check an apply.</summary>
    public static SavedConfig? ReadSavedConfig(string adapterId)
    {
        using var reg = Registry.LocalMachine.OpenSubKey(TcpipInterfaces + adapterId);
        if (reg == null) return null;
        return new SavedConfig(
            (reg.GetValue("EnableDHCP") as int? ?? 0) == 1,
            (reg.GetValue("IPAddress") as string[] ?? Array.Empty<string>()).Where(s => s.Length > 0 && s != "0.0.0.0").ToList(),
            (reg.GetValue("SubnetMask") as string[] ?? Array.Empty<string>()).Where(s => s.Length > 0 && s != "0.0.0.0").ToList(),
            (reg.GetValue("DefaultGateway") as string[] ?? Array.Empty<string>()).Where(s => s.Length > 0).ToList(),
            SplitList(reg.GetValue("NameServer") as string));
    }

    public sealed record SavedConfig(bool Dhcp, List<string> Ips, List<string> Masks, List<string> Gateways, List<string> DnsServers);

    internal static bool IsVirtualAdapter(string name, string description)
    {
        var text = (name + " " + description).ToLowerInvariant();
        return VirtualHints.Any(text.Contains);
    }

    private static bool IsApipa(IPAddress a) => a.GetAddressBytes() is [169, 254, ..];

    private static List<string> SplitList(string? s) =>
        string.IsNullOrWhiteSpace(s) ? new List<string>() : s.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries).ToList();
}
