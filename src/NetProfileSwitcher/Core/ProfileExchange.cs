using System.Text;
using System.Text.Json;

namespace NetProfileSwitcher.Core;

/// <summary>Import/export in CSV, JSON, and Simple IP Config's profiles.ini (import only).</summary>
public static class ProfileExchange
{
    public const string OpenFilter =
        "All supported files (*.csv;*.json;*.ini;*.txt)|*.csv;*.json;*.ini;*.txt|CSV (*.csv)|*.csv|JSON (*.json)|*.json|Simple IP Config profiles.ini (*.ini)|*.ini|All files (*.*)|*.*";
    public const string SaveFilter = "CSV - opens in Excel (*.csv)|*.csv|JSON (*.json)|*.json";

    public sealed record ImportResult(List<Profile> Profiles, List<string> Warnings, string FormatDescription);

    public static ImportResult Import(string path)
    {
        var text = ReadTextAnyEncoding(File.ReadAllBytes(path));
        var warnings = new List<string>();
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var trimmed = text.TrimStart('﻿', ' ', '\r', '\n', '\t');

        // INI before JSON: both can start with '['.
        if (ext == ".ini" || (ext != ".json" && trimmed.StartsWith('[') && LegacyIniImporter.LooksLikeLegacyIni(text)))
            return new ImportResult(LegacyIniImporter.Read(text, warnings), warnings, "Simple IP Config profiles.ini");
        if (ext == ".json" || trimmed.StartsWith('{') || trimmed.StartsWith('['))
            return new ImportResult(ReadJson(trimmed), warnings, "JSON");
        return new ImportResult(CsvFormat.Read(text, warnings), warnings, "CSV");
    }

    public static List<Profile> ReadJson(string json)
    {
        List<Profile> list;
        if (json.TrimStart().StartsWith('['))
            list = JsonSerializer.Deserialize<List<Profile>>(json, ProfileStore.JsonOptions) ?? new();
        else
            list = JsonSerializer.Deserialize<ProfileDocument>(json, ProfileStore.JsonOptions)?.Profiles ?? new();
        list.RemoveAll(p => string.IsNullOrWhiteSpace(p.Name));
        foreach (var p in list) p.Normalize();
        return list;
    }

    public static void Export(string path, IEnumerable<Profile> profiles)
    {
        if (Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
            File.WriteAllText(path, ToJson(profiles), new UTF8Encoding(false));
        else
            CsvFormat.WriteFile(path, profiles);
    }

    public static string ToJson(IEnumerable<Profile> profiles)
    {
        var doc = new ProfileDocument
        {
            AppVersion = AppInfo.VersionString,
            ExportedUtc = DateTime.UtcNow,
            ComputerName = Environment.MachineName,
            Profiles = profiles.ToList(),
        };
        return JsonSerializer.Serialize(doc, ProfileStore.JsonOptions);
    }

    /// <summary>Handles UTF-8 (with/without BOM), UTF-16 with BOM, and falls back to the Windows ANSI code page.</summary>
    internal static string ReadTextAnyEncoding(byte[] bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1252).GetString(bytes);
        }
    }
}
