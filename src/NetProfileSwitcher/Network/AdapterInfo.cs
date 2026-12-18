using System.Net.NetworkInformation;

namespace NetProfileSwitcher.Network;

/// <summary>Snapshot of one network adapter and its IPv4 settings.</summary>
public sealed class AdapterInfo
{
    public string Name { get; init; } = "";          // connection name, e.g. "Ethernet 2"
    public string Description { get; init; } = "";   // hardware name, e.g. "Intel(R) Ethernet I219-V"
    public string Id { get; init; } = "";            // GUID, e.g. "{1234...}"
    public int Index { get; init; }                  // IPv4 interface index (used for netsh)
    public OperationalStatus Status { get; init; }
    public NetworkInterfaceType Type { get; init; }
    public string Mac { get; init; } = "";
    public long SpeedBps { get; init; }
    public bool IsVirtual { get; init; }

    public bool IpDhcp { get; init; }
    public bool DnsDhcp { get; init; }
    public List<(string Ip, string Mask)> Addresses { get; init; } = new();
    public List<string> Gateways { get; init; } = new();
    public List<string> DnsServers { get; init; } = new();
    public string DhcpServer { get; init; } = "";
    /// <summary>True when the addresses shown come from saved settings because the adapter is unplugged.</summary>
    public bool FromSavedConfig { get; init; }

    public bool IsUp => Status == OperationalStatus.Up;

    public string StatusText => Status switch
    {
        OperationalStatus.Up => SpeedBps > 0 ? $"Connected ({FormatSpeed(SpeedBps)})" : "Connected",
        OperationalStatus.Down => "Disconnected / cable unplugged",
        OperationalStatus.Dormant => "Waiting (dormant)",
        OperationalStatus.NotPresent => "Not present",
        _ => Status.ToString(),
    };

    public string DisplayName => $"{Name}  —  {Description}{(IsUp ? "" : "  (disconnected)")}";
    public override string ToString() => DisplayName;

    private static string FormatSpeed(long bps) =>
        bps >= 1_000_000_000 ? $"{bps / 1_000_000_000.0:0.#} Gbps" : $"{bps / 1_000_000.0:0} Mbps";
}
