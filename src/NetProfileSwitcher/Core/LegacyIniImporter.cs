using System.Text;

namespace NetProfileSwitcher.Core;

/// <summary>
/// Reads the profiles.ini written by Simple IP Config so existing profiles can be brought over.
/// Each INI section is one profile (except [Options]). Section names encode '[' ']' and newlines
/// as {lb} {rb} {crlf}. Booleans are "true"/"false" (or 1/0).
/// </summary>
public static class LegacyIniImporter
{
    public static bool LooksLikeLegacyIni(string text) =>
        text.Contains("IpAddress=", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("IpAuto=", StringComparison.OrdinalIgnoreCase);

    public static List<Profile> Read(string text, List<string> warnings)
    {
        var result = new List<Profile>();
        Dictionary<string, string>? current = null;
        string? currentName = null;

        void Flush()
        {
            if (current == null || currentName == null) return;
            if (currentName.Equals("Options", StringComparison.OrdinalIgnoreCase)) return;
            result.Add(ToProfile(currentName, current, warnings));
        }

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#')) continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                Flush();
                currentName = Decode(line[1..^1]);
                current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                continue;
            }
            int eq = line.IndexOf('=');
            if (current == null || eq <= 0) continue;
            current[line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        Flush();
        return result;
    }

    private static Profile ToProfile(string name, Dictionary<string, string> v, List<string> warnings)
    {
        string Get(string k) => v.TryGetValue(k, out var s) ? s : "";
        bool Bool(string k) => Get(k).Equals("true", StringComparison.OrdinalIgnoreCase) || Get(k) == "1";

        var p = new Profile
        {
            Name = name.Trim().Length == 0 ? "Imported profile" : name,
            IpDhcp = Bool("IpAuto"),
            IpAddress = Get("IpAddress"),
            SubnetMask = Get("IpSubnet"),
            Gateway = Get("IpGateway"),
            DnsDhcp = Bool("DnsAuto"),
            DnsPrimary = Get("IpDnsPref"),
            DnsSecondary = Get("IpDnsAlt"),
            AdapterName = Decode(Get("AdapterName")),
            Notes = Decode(Get("Memo")).Replace("\r\n", Environment.NewLine),
        };
        if (!p.IpDhcp && p.DnsDhcp)
            warnings.Add($"\"{p.Name}\": static IP with automatic DNS isn't possible in Windows; imported with no DNS servers.");
        p.Normalize();
        return p;
    }

    private static string Decode(string s) =>
        s.Replace("{lb}", "[").Replace("{rb}", "]").Replace("{crlf}", "\r\n");
}
