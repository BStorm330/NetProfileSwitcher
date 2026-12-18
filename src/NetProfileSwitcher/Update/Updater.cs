using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using NetProfileSwitcher.Core;

namespace NetProfileSwitcher.Update;

public sealed record ReleaseInfo(Version Version, string Tag, string PageUrl, string? ExeUrl, string? Sha256, string Notes);

/// <summary>
/// Checks GitHub Releases for a newer version and can swap the running .exe for it.
/// Windows lets a running .exe be renamed, so: rename current -> .old, move new into place, restart.
/// </summary>
public static class Updater
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("NetProfileSwitcher", AppInfo.VersionString));
        c.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return c;
    }

    public static async Task<ReleaseInfo?> GetLatestAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(AppInfo.UpdateRepository)) return null;
        using var resp = await Http.GetAsync($"https://api.github.com/repos/{AppInfo.UpdateRepository}/releases/latest", ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return null; // no releases yet
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!TryParseVersion(tag, out var version)) return null;

        string? exeUrl = null, sha = null;
        if (root.TryGetProperty("assets", out var assets))
            foreach (var a in assets.EnumerateArray())
            {
                var name = a.GetProperty("name").GetString() ?? "";
                if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                exeUrl = a.GetProperty("browser_download_url").GetString();
                if (a.TryGetProperty("digest", out var d) && d.GetString() is { } digest && digest.StartsWith("sha256:"))
                    sha = digest["sha256:".Length..];
                break;
            }

        return new ReleaseInfo(version, tag, root.GetProperty("html_url").GetString() ?? AppInfo.ProjectUrl, exeUrl, sha,
            root.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "");
    }

    public static bool IsNewer(ReleaseInfo r) => r.Version > new Version(AppInfo.Version.Major, AppInfo.Version.Minor, Math.Max(0, AppInfo.Version.Build));

    internal static bool TryParseVersion(string tag, out Version version)
    {
        var t = tag.Trim().TrimStart('v', 'V');
        int dash = t.IndexOfAny(new[] { '-', '+' });
        if (dash >= 0) t = t[..dash];
        if (Version.TryParse(t, out var v))
        {
            version = new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            return true;
        }
        version = new Version(0, 0, 0);
        return false;
    }

    /// <summary>Downloads the new .exe and puts it in place of the running one. Returns false if the folder isn't writable.</summary>
    public static async Task<bool> DownloadAndSwapAsync(ReleaseInfo release, IProgress<int>? progress, CancellationToken ct = default)
    {
        if (release.ExeUrl == null) return false;
        var exe = AppPaths.ExePath;
        var download = exe + ".download";
        var old = exe + ".old";

        using (var resp = await Http.GetAsync(release.ExeUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? 0;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(download);
            var buf = new byte[81920];
            long done = 0;
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0) progress?.Report((int)(done * 100 / total));
            }
        }

        var bytes = await File.ReadAllBytesAsync(download, ct);
        if (bytes.Length < 1_000_000 || bytes[0] != (byte)'M' || bytes[1] != (byte)'Z')
        {
            File.Delete(download);
            throw new InvalidDataException("The downloaded file isn't a valid program.");
        }
        if (release.Sha256 != null && !Convert.ToHexString(SHA256.HashData(bytes)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(download);
            throw new InvalidDataException("The download's checksum doesn't match the release. Nothing was changed.");
        }

        if (File.Exists(old)) File.Delete(old);
        File.Move(exe, old);
        try { File.Move(download, exe); }
        catch { File.Move(old, exe); throw; }
        return true;
    }

    public static void RestartUpdated() =>
        Process.Start(new ProcessStartInfo(AppPaths.ExePath, "--updated") { UseShellExecute = true });

    /// <summary>Removes the previous version left behind by an update.</summary>
    public static void CleanupAfterUpdate()
    {
        foreach (var leftover in new[] { AppPaths.ExePath + ".old", AppPaths.ExePath + ".download" })
            for (int i = 0; i < 10 && File.Exists(leftover); i++)
            {
                try { File.Delete(leftover); }
                catch { Thread.Sleep(300); }
            }
    }

    public static void OpenUrl(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}
