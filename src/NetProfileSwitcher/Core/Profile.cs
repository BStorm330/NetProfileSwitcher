namespace NetProfileSwitcher.Core;

/// <summary>One saved set of IPv4 settings.</summary>
public sealed class Profile
{
    public string Name { get; set; } = "";

    /// <summary>True = get the IP address automatically (DHCP).</summary>
    public bool IpDhcp { get; set; }
    public string IpAddress { get; set; } = "";
    public string SubnetMask { get; set; } = "";
    public string Gateway { get; set; } = "";

    /// <summary>True = get DNS servers automatically (only meaningful with DHCP).</summary>
    public bool DnsDhcp { get; set; }
    public string DnsPrimary { get; set; } = "";
    public string DnsSecondary { get; set; } = "";

    /// <summary>Connection name of the adapter this profile belongs to (e.g. "Ethernet 2"). Empty = any adapter.</summary>
    public string AdapterName { get; set; } = "";
    public string Notes { get; set; } = "";

    public Profile Clone() => (Profile)MemberwiseClone();

    /// <summary>Short one-line description, e.g. "192.168.1.10/24" or "DHCP".</summary>
    public string Summary
    {
        get
        {
            if (IpDhcp) return DnsDhcp ? "DHCP" : "DHCP, static DNS";
            var prefix = IPv4.TryMaskToPrefix(SubnetMask, out int p) ? "/" + p : "";
            return string.IsNullOrWhiteSpace(IpAddress) ? "Static (no IP)" : IpAddress + prefix;
        }
    }

    public bool SameSettingsAs(Profile o) =>
        Name == o.Name && IpDhcp == o.IpDhcp && IpAddress == o.IpAddress && SubnetMask == o.SubnetMask &&
        Gateway == o.Gateway && DnsDhcp == o.DnsDhcp && DnsPrimary == o.DnsPrimary &&
        DnsSecondary == o.DnsSecondary && AdapterName == o.AdapterName && Notes == o.Notes;

    /// <summary>Trims fields and fixes combinations Windows does not allow.</summary>
    public void Normalize()
    {
        Name = (Name ?? "").Trim();
        IpAddress = (IpAddress ?? "").Trim();
        SubnetMask = IPv4.NormalizeMask(SubnetMask ?? "");
        Gateway = (Gateway ?? "").Trim();
        DnsPrimary = (DnsPrimary ?? "").Trim();
        DnsSecondary = (DnsSecondary ?? "").Trim();
        AdapterName = (AdapterName ?? "").Trim();
        Notes = Notes ?? "";
        // Windows can't get DNS from DHCP while the IP is static.
        if (!IpDhcp) DnsDhcp = false;
        if (DnsPrimary.Length == 0 && DnsSecondary.Length > 0)
        {
            DnsPrimary = DnsSecondary;
            DnsSecondary = "";
        }
    }

    /// <summary>Returns problems that block applying/saving (errors) and things worth a look (warnings).</summary>
    public (List<string> Errors, List<string> Warnings) Validate()
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        if (string.IsNullOrWhiteSpace(Name)) errors.Add("The profile needs a name.");

        if (!IpDhcp)
        {
            if (!IPv4.TryParse(IpAddress, out var ip)) errors.Add("IP address is missing or not valid (example: 192.168.1.10).");
            if (!IPv4.TryParseMask(SubnetMask, out var mask)) errors.Add("Subnet mask is missing or not valid (example: 255.255.255.0 or /24).");
            if (Gateway.Length > 0 && !IPv4.TryParse(Gateway, out _)) errors.Add("Gateway is not a valid IPv4 address. Leave it blank for no gateway.");

            if (errors.Count == 0)
            {
                if (IPv4.IsNetworkOrBroadcast(ip, mask)) errors.Add($"{IpAddress} is the network or broadcast address of that subnet. Pick another address.");
                if (Gateway.Length > 0 && IPv4.TryParse(Gateway, out var gw))
                {
                    if (!IPv4.SameSubnet(ip, gw, mask)) warnings.Add($"Gateway {Gateway} is not in the same subnet as {IpAddress}/{IPv4.MaskToPrefix(mask)}.");
                    if (gw == ip) errors.Add("The gateway can't be the same as the IP address.");
                }
            }
        }
        if (!DnsDhcp)
        {
            if (DnsPrimary.Length > 0 && !IPv4.TryParse(DnsPrimary, out _)) errors.Add("Preferred DNS server is not a valid IPv4 address.");
            if (DnsSecondary.Length > 0 && !IPv4.TryParse(DnsSecondary, out _)) errors.Add("Alternate DNS server is not a valid IPv4 address.");
        }
        return (errors, warnings);
    }
}
