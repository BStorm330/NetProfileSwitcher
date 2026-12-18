using NetProfileSwitcher.Core;

namespace NetProfileSwitcher.Tests;

public class IPv4Tests
{
    [Theory]
    [InlineData("192.168.1.10", true)]
    [InlineData(" 10.0.0.1 ", true)]
    [InlineData("0.0.0.0", true)]
    [InlineData("255.255.255.255", true)]
    [InlineData("256.1.1.1", false)]
    [InlineData("10.1.1", false)]
    [InlineData("10.1.1.1.1", false)]
    [InlineData("10.a.1.1", false)]
    [InlineData("1234.1.1.1", false)]
    [InlineData("", false)]
    [InlineData("10..1.1", false)]
    public void Parse(string text, bool ok) => Assert.Equal(ok, IPv4.TryParse(text, out _));

    [Theory]
    [InlineData("255.255.255.0", 24)]
    [InlineData("/24", 24)]
    [InlineData("24", 24)]
    [InlineData("255.255.0.0", 16)]
    [InlineData("255.255.255.252", 30)]
    [InlineData("/32", 32)]
    public void Masks(string text, int prefix)
    {
        Assert.True(IPv4.TryMaskToPrefix(text, out var p));
        Assert.Equal(prefix, p);
    }

    [Theory]
    [InlineData("255.0.255.0")]
    [InlineData("0.0.0.0")]
    [InlineData("/33")]
    [InlineData("/0")]
    [InlineData("255.255.255.1")]
    public void BadMasks(string text) => Assert.False(IPv4.TryParseMask(text, out _));

    [Fact]
    public void NormalizeMaskTurnsPrefixIntoDotted()
    {
        Assert.Equal("255.255.255.0", IPv4.NormalizeMask("/24"));
        Assert.Equal("255.255.252.0", IPv4.NormalizeMask("22"));
        Assert.Equal("255.255.255.0", IPv4.NormalizeMask(" 255.255.255.0 "));
    }

    [Fact]
    public void NetworkAndBroadcast()
    {
        IPv4.TryParseMask("/24", out var m24);
        IPv4.TryParse("192.168.1.0", out var net);
        IPv4.TryParse("192.168.1.255", out var bc);
        IPv4.TryParse("192.168.1.1", out var host);
        Assert.True(IPv4.IsNetworkOrBroadcast(net, m24));
        Assert.True(IPv4.IsNetworkOrBroadcast(bc, m24));
        Assert.False(IPv4.IsNetworkOrBroadcast(host, m24));
        IPv4.TryParseMask("/31", out var m31);
        Assert.False(IPv4.IsNetworkOrBroadcast(net, m31)); // point-to-point links use both addresses
    }
}

public class ProfileTests
{
    private static Profile Static(string ip = "192.168.1.10", string mask = "255.255.255.0", string gw = "192.168.1.1") =>
        new() { Name = "Test", IpAddress = ip, SubnetMask = mask, Gateway = gw };

    [Fact]
    public void ValidStaticProfile() => Assert.Empty(Static().Validate().Errors);

    [Fact]
    public void GatewayIsOptional() => Assert.Empty(Static(gw: "").Validate().Errors);

    [Fact]
    public void GatewayOutsideSubnetIsOnlyAWarning()
    {
        var (errors, warnings) = Static(gw: "10.0.0.1").Validate();
        Assert.Empty(errors);
        Assert.Single(warnings);
    }

    [Fact]
    public void BroadcastAddressIsRejected() => Assert.NotEmpty(Static(ip: "192.168.1.255").Validate().Errors);

    [Fact]
    public void MissingNameIsRejected() => Assert.NotEmpty(new Profile { IpDhcp = true, DnsDhcp = true }.Validate().Errors);

    [Fact]
    public void NormalizeFixesImpossibleCombos()
    {
        var p = new Profile { Name = " X ", IpDhcp = false, DnsDhcp = true, DnsSecondary = "8.8.8.8", SubnetMask = "/16" };
        p.Normalize();
        Assert.Equal("X", p.Name);
        Assert.False(p.DnsDhcp);                 // static IP can't use DHCP DNS
        Assert.Equal("8.8.8.8", p.DnsPrimary);   // lone alternate moves up
        Assert.Equal("", p.DnsSecondary);
        Assert.Equal("255.255.0.0", p.SubnetMask);
    }

    [Fact]
    public void UniqueNames()
    {
        var existing = new[] { "Lab", "Lab (2)", "Office" };
        Assert.Equal("Lab (3)", ProfileStore.UniqueName("Lab", existing));
        Assert.Equal("lab (3)", ProfileStore.UniqueName("lab (2)", existing)); // keeps the typed casing
        Assert.Equal("Home", ProfileStore.UniqueName("Home", existing));
    }
}
