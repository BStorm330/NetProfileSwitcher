using System.Text;

namespace NetProfileSwitcher.Core;

/// <summary>
/// Plain CSV that opens in Excel/Google Sheets. One row per profile.
/// Import is forgiving: column order doesn't matter, common header aliases are understood,
/// and ';' delimited files (European Excel) work too.
/// </summary>
public static class CsvFormat
{
    public static readonly string[] Header =
        { "Name", "IpMode", "IpAddress", "SubnetMask", "Gateway", "DnsMode", "DnsPrimary", "DnsSecondary", "Adapter", "Notes" };

    public static string Write(IEnumerable<Profile> profiles)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", Header));
        foreach (var p in profiles)
        {
            string[] row =
            {
                p.Name, p.IpDhcp ? "DHCP" : "Static", p.IpAddress, p.SubnetMask, p.Gateway,
                p.DnsDhcp ? "DHCP" : "Static", p.DnsPrimary, p.DnsSecondary, p.AdapterName, p.Notes,
            };
            sb.AppendLine(string.Join(",", row.Select(Quote)));
        }
        return sb.ToString();
    }

    public static void WriteFile(string path, IEnumerable<Profile> profiles) =>
        File.WriteAllText(path, Write(profiles), new UTF8Encoding(true)); // BOM so Excel reads UTF-8 correctly

    private static string Quote(string? v)
    {
        v ??= "";
        bool needs = v.IndexOfAny(new[] { ',', ';', '"', '\r', '\n' }) >= 0 || v.StartsWith(' ') || v.EndsWith(' ');
        return needs ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }

    private static readonly Dictionary<string, string> Aliases = BuildAliases();

    private static Dictionary<string, string> BuildAliases()
    {
        var map = new Dictionary<string, string>();
        void Add(string field, params string[] names) { foreach (var n in names) map[n] = field; }
        Add("name", "name", "profile", "profilename");
        Add("ipmode", "ipmode", "mode", "ipauto", "dhcp", "ipdhcp", "iptype");
        Add("ip", "ipaddress", "ip", "address", "ipv4", "ipv4address");
        Add("mask", "subnetmask", "subnet", "mask", "netmask", "ipsubnet", "prefix");
        Add("gw", "gateway", "router", "defaultgateway", "gw", "ipgateway");
        Add("dnsmode", "dnsmode", "dnsauto", "dnsdhcp", "dnstype");
        Add("dns1", "dnsprimary", "dns1", "preferreddns", "primarydns", "dns", "ipdnspref", "dnspreferred");
        Add("dns2", "dnssecondary", "dns2", "alternatedns", "secondarydns", "ipdnsalt", "dnsalternate");
        Add("adapter", "adapter", "adaptername", "interface", "interfacename", "nic", "connection");
        Add("notes", "notes", "memo", "description", "comment", "comments");
        return map;
    }

    private static string Key(string header) =>
        new string(header.Trim().ToLowerInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());

    public static List<Profile> Read(string text, List<string> warnings)
    {
        var rows = Parse(text);
        var result = new List<Profile>();
        if (rows.Count == 0) return result;

        var columns = rows[0].Select(h => Aliases.GetValueOrDefault(Key(h))).ToArray();
        if (!columns.Contains("name"))
            throw new FormatException("The CSV needs a header row with at least a \"Name\" column.");

        for (int r = 1; r < rows.Count; r++)
        {
            var row = rows[r];
            if (row.All(string.IsNullOrWhiteSpace)) continue;
            var f = new Dictionary<string, string>();
            for (int c = 0; c < row.Count && c < columns.Length; c++)
                if (columns[c] is { } field && !f.ContainsKey(field)) f[field] = row[c].Trim();

            var name = f.GetValueOrDefault("name", "");
            if (name.Length == 0) { warnings.Add($"Row {r + 1} skipped: no profile name."); continue; }

            var p = new Profile
            {
                Name = name,
                IpAddress = f.GetValueOrDefault("ip", ""),
                SubnetMask = f.GetValueOrDefault("mask", ""),
                Gateway = f.GetValueOrDefault("gw", ""),
                DnsPrimary = f.GetValueOrDefault("dns1", ""),
                DnsSecondary = f.GetValueOrDefault("dns2", ""),
                AdapterName = f.GetValueOrDefault("adapter", ""),
                Notes = f.GetValueOrDefault("notes", ""),
            };
            p.IpDhcp = ParseIsDhcp(f.GetValueOrDefault("ipmode", "")) ?? (p.IpAddress.Length == 0);
            p.DnsDhcp = ParseIsDhcp(f.GetValueOrDefault("dnsmode", "")) ?? (p.IpDhcp && p.DnsPrimary.Length == 0 && p.DnsSecondary.Length == 0);
            if (!p.IpDhcp && p.SubnetMask.Length == 0 && p.IpAddress.Length > 0)
            {
                p.SubnetMask = IPv4.DefaultMask;
                warnings.Add($"\"{name}\": no subnet mask given, used {IPv4.DefaultMask}.");
            }
            p.Normalize();
            result.Add(p);
        }
        return result;
    }

    /// <summary>true = DHCP/automatic, false = static, null = not stated.</summary>
    internal static bool? ParseIsDhcp(string v) => v.Trim().ToLowerInvariant() switch
    {
        "" => null,
        "dhcp" or "auto" or "automatic" or "obtain" or "true" or "yes" or "y" or "1" => true,
        "static" or "manual" or "fixed" or "false" or "no" or "n" or "0" => false,
        _ => null,
    };

    /// <summary>RFC 4180 parser: quoted fields, doubled quotes, newlines inside quotes. Auto-detects ',' vs ';' vs tab.</summary>
    internal static List<List<string>> Parse(string text)
    {
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        char delim = DetectDelimiter(text);
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else inQuotes = false;
                }
                else field.Append(ch);
            }
            else if (ch == '"' && field.Length == 0) inQuotes = true;
            else if (ch == delim) { row.Add(field.ToString()); field.Clear(); }
            else if (ch == '\r' || ch == '\n')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString()); field.Clear();
                rows.Add(row); row = new List<string>();
            }
            else field.Append(ch);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows;
    }

    private static char DetectDelimiter(string text)
    {
        int end = text.IndexOfAny(new[] { '\r', '\n' });
        var first = end < 0 ? text : text[..end];
        int commas = first.Count(c => c == ','), semis = first.Count(c => c == ';'), tabs = first.Count(c => c == '\t');
        if (tabs > commas && tabs > semis) return '\t';
        return semis > commas ? ';' : ',';
    }
}
