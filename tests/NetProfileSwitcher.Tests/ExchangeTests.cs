using System.Text;
using NetProfileSwitcher.Core;

namespace NetProfileSwitcher.Tests;

public class ExchangeTests
{
    private static List<Profile> Sample() => new()
    {
        new Profile { Name = "Office", IpDhcp = true, DnsDhcp = true, AdapterName = "Ethernet" },
        new Profile
        {
            Name = "PLC, \"direct\"", IpAddress = "192.168.0.50", SubnetMask = "255.255.255.0", Gateway = "",
            DnsPrimary = "1.1.1.1", DnsSecondary = "8.8.8.8", AdapterName = "Ethernet 2",
            Notes = "Line 1\r\nLine 2; with semicolon, and comma",
        },
    };

    [Fact]
    public void CsvRoundTripKeepsEverything()
    {
        var csv = CsvFormat.Write(Sample());
        var back = CsvFormat.Read(csv, new List<string>());
        Assert.Equal(2, back.Count);
        for (int i = 0; i < 2; i++)
        {
            var original = Sample()[i];
            original.Normalize();
            Assert.True(original.SameSettingsAs(back[i]), $"row {i} differs");
        }
    }

    [Fact]
    public void CsvImportIsForgiving()
    {
        // Different column order, alias headers, semicolons (European Excel), missing modes and masks.
        var csv = "Profile;IP;Subnet;Router;DNS1;Interface\n" +
                  "Lab;10.0.0.5;/24;10.0.0.1;10.0.0.1;Ethernet 3\n" +
                  "Home DHCP;;;;;\n" +
                  "NoMask;172.16.0.9;;;;\n" +
                  ";1.2.3.4;;;;\n";
        var warnings = new List<string>();
        var list = CsvFormat.Read(csv, warnings);
        Assert.Equal(3, list.Count);

        Assert.False(list[0].IpDhcp);
        Assert.Equal("255.255.255.0", list[0].SubnetMask);
        Assert.Equal("10.0.0.1", list[0].Gateway);
        Assert.Equal("Ethernet 3", list[0].AdapterName);

        Assert.True(list[1].IpDhcp);
        Assert.True(list[1].DnsDhcp);

        Assert.Equal("255.255.255.0", list[2].SubnetMask); // defaulted, with a warning
        Assert.Equal(2, warnings.Count);                   // default mask + nameless row skipped
    }

    [Fact]
    public void CsvWithoutNameColumnIsRejected() =>
        Assert.Throws<FormatException>(() => CsvFormat.Read("IP,Subnet\n1.2.3.4,/24\n", new List<string>()));

    [Fact]
    public void JsonRoundTrip()
    {
        var json = ProfileExchange.ToJson(Sample());
        var back = ProfileExchange.ReadJson(json);
        Assert.Equal(2, back.Count);
        Assert.Equal("PLC, \"direct\"", back[1].Name);
        Assert.Equal("Line 1\r\nLine 2; with semicolon, and comma", back[1].Notes);
    }

    private const string LegacyIni =
        "[Options]\r\nVersion=2.9.7\r\nMinToTray=1\r\n" +
        "[Home]\r\nIpAuto=true\r\nIpAddress=\r\nIpSubnet=\r\nIpGateway=\r\nDnsAuto=true\r\nIpDnsPref=\r\nIpDnsAlt=\r\nRegisterDns=false\r\nAdapterName=Wi-Fi\r\nMemo=\r\n" +
        "[PLC {lb}Line 4{rb}]\r\nAdapterName=Ethernet 2\r\nIpAuto=false\r\nIpAddress=192.168.10.20\r\nIpSubnet=255.255.255.0\r\nIpGateway=\r\n" +
        "DnsAuto=false\r\nIpDnsPref=\r\nIpDnsAlt=8.8.4.4\r\nRegisterDns=true\r\nMemo=first{crlf}second\r\n" +
        "[Weird]\r\nIpAuto=0\r\nIpAddress=10.1.1.1\r\nIpSubnet=255.0.0.0\r\nIpGateway=10.0.0.1\r\nDnsAuto=1\r\n";

    [Fact]
    public void ImportsSimpleIpConfigIni()
    {
        var warnings = new List<string>();
        var list = LegacyIniImporter.Read(LegacyIni, warnings);
        Assert.Equal(3, list.Count);                        // [Options] skipped

        Assert.Equal("Home", list[0].Name);
        Assert.True(list[0].IpDhcp && list[0].DnsDhcp);
        Assert.Equal("Wi-Fi", list[0].AdapterName);

        var plc = list[1];
        Assert.Equal("PLC [Line 4]", plc.Name);             // {lb}/{rb} decoded
        Assert.False(plc.IpDhcp);
        Assert.Equal("192.168.10.20", plc.IpAddress);
        Assert.Equal("8.8.4.4", plc.DnsPrimary);            // lone alternate moved up
        Assert.Equal("first\r\nsecond", plc.Notes.Replace(Environment.NewLine, "\r\n"));

        Assert.False(list[2].DnsDhcp);                      // static IP + auto DNS isn't possible
        Assert.Single(warnings);
    }

    [Fact]
    public void ImportDetectsFormatFromContent()
    {
        var dir = Directory.CreateTempSubdirectory("nps-test-").FullName;
        try
        {
            var ini = Path.Combine(dir, "profiles.ini");
            File.WriteAllText(ini, LegacyIni, Encoding.Latin1);
            Assert.Equal(3, ProfileExchange.Import(ini).Profiles.Count);

            var csv = Path.Combine(dir, "export.csv");
            ProfileExchange.Export(csv, Sample());
            var r = ProfileExchange.Import(csv);
            Assert.Equal("CSV", r.FormatDescription);
            Assert.Equal(2, r.Profiles.Count);

            var json = Path.Combine(dir, "export.json");
            ProfileExchange.Export(json, Sample());
            Assert.Equal("JSON", ProfileExchange.Import(json).FormatDescription);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void AnsiEncodedFilesAreReadCorrectly()
    {
        var bytes = Encoding.Latin1.GetBytes("Name,IP\nCafé,10.0.0.1\n");
        Assert.Contains("Café", ProfileExchange.ReadTextAnyEncoding(bytes));
    }

    [Fact]
    public void StoreSavesAtomicallyAndKeepsBackup()
    {
        var dir = Directory.CreateTempSubdirectory("nps-store-").FullName;
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            ProfileStore.SaveProfiles(Sample(), path);
            ProfileStore.SaveProfiles(Sample().Take(1), path);
            Assert.Single(ProfileStore.LoadProfiles(path));
            Assert.True(File.Exists(path + ".bak"));
            Assert.Equal(2, ProfileStore.LoadProfiles(path + ".bak").Count);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void BackupWritesOneFilePerPc()
    {
        var dir = Directory.CreateTempSubdirectory("nps-backup-").FullName;
        try
        {
            var settings = new AppSettings { BackupFolder = dir, BackupFormat = "csv" };
            var path = BackupService.Write(settings, Sample());
            Assert.NotNull(path);
            Assert.Contains(Environment.MachineName, Path.GetFileName(path!), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(2, ProfileExchange.Import(path!).Profiles.Count);
            Assert.Null(BackupService.Write(new AppSettings(), Sample()));
        }
        finally { Directory.Delete(dir, true); }
    }
}
