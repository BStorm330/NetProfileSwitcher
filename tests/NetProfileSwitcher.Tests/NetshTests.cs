using NetProfileSwitcher.Core;
using NetProfileSwitcher.Network;
using NetProfileSwitcher.Update;

namespace NetProfileSwitcher.Tests;

public class NetshTests
{
    private static string[] Commands(Profile p, AdapterService.SavedConfig? current = null)
    {
        p.Normalize();
        return NetshApplier.BuildCommands(p, 12, current).Select(c => string.Join(" ", c.Args)).ToArray();
    }

    [Fact]
    public void StaticWithGatewayAndTwoDns()
    {
        var cmds = Commands(new Profile
        {
            Name = "x", IpAddress = "192.168.1.10", SubnetMask = "/24", Gateway = "192.168.1.1", DnsPrimary = "1.1.1.1", DnsSecondary = "8.8.8.8",
        });
        Assert.Equal(new[]
        {
            "interface ipv4 set address name=12 source=static address=192.168.1.10 mask=255.255.255.0 gateway=192.168.1.1",
            "interface ipv4 set dnsservers name=12 source=static address=1.1.1.1 register=primary validate=no",
            "interface ipv4 add dnsservers name=12 address=8.8.8.8 index=2 validate=no",
        }, cmds);
    }

    [Fact]
    public void StaticWithoutGatewayOrDnsClearsThem()
    {
        var cmds = Commands(new Profile { Name = "x", IpAddress = "10.0.0.2", SubnetMask = "255.0.0.0" });
        Assert.Equal(new[]
        {
            "interface ipv4 set address name=12 source=static address=10.0.0.2 mask=255.0.0.0 gateway=none",
            "interface ipv4 set dnsservers name=12 source=static address=none register=primary",
        }, cmds);
    }

    [Fact]
    public void DhcpRemovesOldStaticGatewayFirst()
    {
        var current = new AdapterService.SavedConfig(false, new() { "10.0.0.2" }, new() { "255.0.0.0" }, new() { "10.0.0.1" }, new() { "10.0.0.1" });
        var cmds = Commands(new Profile { Name = "x", IpDhcp = true, DnsDhcp = true }, current);
        Assert.Equal(new[]
        {
            "interface ipv4 delete route prefix=0.0.0.0/0 interface=12 nexthop=10.0.0.1",
            "interface ipv4 set address name=12 source=dhcp",
            "interface ipv4 set dnsservers name=12 source=dhcp",
        }, cmds);
    }

    [Fact]
    public void DhcpWithStaticDns()
    {
        var cmds = Commands(new Profile { Name = "x", IpDhcp = true, DnsDhcp = false, DnsPrimary = "9.9.9.9" });
        Assert.Equal("interface ipv4 set address name=12 source=dhcp", cmds[0]);
        Assert.Equal("interface ipv4 set dnsservers name=12 source=static address=9.9.9.9 register=primary validate=no", cmds[1]);
        Assert.Equal(2, cmds.Length);
    }

    [Fact]
    public void NetshIsCalledFromSystem32()
    {
        var cmd = NetshApplier.BuildCommands(new Profile { Name = "x", IpDhcp = true, DnsDhcp = true }, 3, null)[0];
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "netsh.exe"), cmd.FileName, ignoreCase: true);
    }

    [Fact]
    public void VerifyMatchesSavedSettings()
    {
        var p = new Profile { Name = "x", IpAddress = "192.168.1.10", SubnetMask = "255.255.255.0", Gateway = "192.168.1.1", DnsPrimary = "1.1.1.1" };
        var good = new AdapterService.SavedConfig(false, new() { "192.168.1.10" }, new() { "255.255.255.0" }, new() { "192.168.1.1" }, new() { "1.1.1.1" });
        Assert.Null(NetshApplier.Compare(p, good));

        Assert.NotNull(NetshApplier.Compare(p, good with { Dhcp = true }));
        Assert.NotNull(NetshApplier.Compare(p, good with { Gateways = new() }));
        Assert.NotNull(NetshApplier.Compare(p, good with { Masks = new() { "255.255.0.0" } }));
        Assert.NotNull(NetshApplier.Compare(p, good with { DnsServers = new() { "8.8.8.8" } }));

        var dhcp = new Profile { Name = "d", IpDhcp = true, DnsDhcp = true };
        Assert.Null(NetshApplier.Compare(dhcp, new AdapterService.SavedConfig(true, new(), new(), new(), new())));
        Assert.NotNull(NetshApplier.Compare(dhcp, new AdapterService.SavedConfig(true, new(), new(), new(), new() { "1.1.1.1" })));
    }

    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("1.4", "1.4.0")]
    [InlineData("v2.0.1-beta", "2.0.1")]
    public void ReleaseTagsParse(string tag, string expected)
    {
        Assert.True(Updater.TryParseVersion(tag, out var v));
        Assert.Equal(Version.Parse(expected), v);
    }

    [Theory]
    [InlineData("vEthernet (Default Switch)", "Hyper-V Virtual Ethernet Adapter", true)]
    [InlineData("Ethernet", "Intel(R) Ethernet Connection I219-V", false)]
    [InlineData("Ethernet 3", "Realtek USB GbE Family Controller", false)]
    [InlineData("Bluetooth Network Connection", "Bluetooth Device (Personal Area Network)", true)]
    public void VirtualAdapterDetection(string name, string desc, bool expected) =>
        Assert.Equal(expected, AdapterService.IsVirtualAdapter(name, desc));
}
