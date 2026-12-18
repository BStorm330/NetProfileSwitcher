using System.Net;
using System.Net.Sockets;

namespace NetProfileSwitcher.Core;

/// <summary>Small IPv4 helpers. Addresses are handled as host-order uint.</summary>
public static class IPv4
{
    /// <summary>Strict dotted-quad parse ("10.1.2.3"). Rejects "10.1", hex, leading/trailing junk.</summary>
    public static bool TryParse(string? text, out uint value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Trim().Split('.');
        if (parts.Length != 4) return false;
        foreach (var part in parts)
        {
            if (part.Length is 0 or > 3 || !part.All(char.IsAsciiDigit)) return false;
            int b = int.Parse(part);
            if (b > 255) return false;
            value = (value << 8) | (uint)b;
        }
        return true;
    }

    public static string ToString(uint value) =>
        $"{value >> 24}.{(value >> 16) & 255}.{(value >> 8) & 255}.{value & 255}";

    public static uint PrefixToMask(int prefix) => prefix <= 0 ? 0u : prefix >= 32 ? uint.MaxValue : uint.MaxValue << (32 - prefix);

    public static int MaskToPrefix(uint mask) => System.Numerics.BitOperations.PopCount(mask);

    public static bool IsValidMask(uint mask)
    {
        // Contiguous ones followed by zeros: inverting gives 0..01..1, and x & (x+1) == 0 for those.
        uint inv = ~mask;
        return mask != 0 && (inv & (inv + 1)) == 0;
    }

    /// <summary>Accepts "255.255.255.0", "/24" or "24".</summary>
    public static bool TryParseMask(string? text, out uint mask)
    {
        mask = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim().TrimStart('/');
        if (t.Length <= 2 && t.All(char.IsAsciiDigit))
        {
            int p = int.Parse(t);
            if (p is < 1 or > 32) return false;
            mask = PrefixToMask(p);
            return true;
        }
        return TryParse(t, out mask) && IsValidMask(mask);
    }

    public static bool TryMaskToPrefix(string? text, out int prefix)
    {
        prefix = 0;
        if (!TryParseMask(text, out var m)) return false;
        prefix = MaskToPrefix(m);
        return true;
    }

    /// <summary>Turns "/24" or "24" into "255.255.255.0"; leaves anything else (trimmed) alone.</summary>
    public static string NormalizeMask(string text)
    {
        var t = text.Trim();
        var bare = t.TrimStart('/');
        if (bare.Length is > 0 and <= 2 && bare.All(char.IsAsciiDigit) && TryParseMask(bare, out var m)) return ToString(m);
        return t;
    }

    public static bool SameSubnet(uint a, uint b, uint mask) => (a & mask) == (b & mask);

    /// <summary>True for the network or broadcast address of subnets that have both (/30 and larger).</summary>
    public static bool IsNetworkOrBroadcast(uint ip, uint mask)
    {
        if (MaskToPrefix(mask) >= 31) return false;
        uint host = ip & ~mask;
        return host == 0 || host == ~mask;
    }

    /// <summary>Default mask suggestion for a typed IP: 255.255.255.0, as most small networks use /24.</summary>
    public const string DefaultMask = "255.255.255.0";

    public static bool IsIPv4(IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork;
}
