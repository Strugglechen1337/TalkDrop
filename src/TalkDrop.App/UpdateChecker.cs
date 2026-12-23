using System.Runtime.InteropServices;
using System.Text.Json;
using TalkDrop.Core;
using TalkDrop.Core.Net;

namespace TalkDrop.App;

internal sealed record UpdateRelease(
    string Version,
    string Url,
    string AssetName,
    string? DownloadUrl,
    string? ChecksumsUrl)
{
    /// <summary>Without checksums the download cannot be verified, so it is only offered in the browser.</summary>
    public bool CanInstall => DownloadUrl is not null && ChecksumsUrl is not null;
}

/// <summary>Looks for a newer GitHub release (no data is sent except the request itself).</summary>
internal static class UpdateChecker
{
    private const string LatestRelease = "https://api.github.com/repos/Strugglechen1337/TalkDrop/releases/latest";

    public static string CurrentAssetName => AssetNameFor(RuntimeInformation.ProcessArchitecture);

    internal static string AssetNameFor(Architecture arch) =>
        arch == Architecture.Arm64 ? "TalkDrop-win-arm64.exe" : "TalkDrop-win-x64.exe";

    public static async Task<UpdateRelease?> CheckAsync(string currentVersion, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestRelease);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await Http.Shared.SendAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null; // 404 = no release published yet
            }

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            var root = doc.RootElement;
            var tag = root.GetProperty("tag_name").GetString() ?? string.Empty;
            if (!IsNewer(tag, currentVersion))
            {
                return null;
            }

            var url = root.GetProperty("html_url").GetString() ?? "https://github.com/Strugglechen1337/TalkDrop/releases";
            var assetName = CurrentAssetName;
            string? downloadUrl = null;
            string? checksumsUrl = null;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                    var dl = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dl))
                    {
                        continue;
                    }

                    if (string.Equals(name, assetName, StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = dl;
                    }
                    else if (string.Equals(name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        checksumsUrl = dl;
                    }
                }
            }

            return new UpdateRelease(tag.TrimStart('v', 'V'), url, assetName, downloadUrl, checksumsUrl);
        }
        catch (Exception ex)
        {
            Log.Info($"Update check skipped: {ex.Message}");
            return null;
        }
    }

    internal static bool IsNewer(string tag, string current) =>
        Version.TryParse(tag.TrimStart('v', 'V').Split('-')[0], out var latest)
        && Version.TryParse(current.Split('-')[0], out var mine)
        && latest > mine;

    internal static string? ParseExpectedSha256(string sha256Sums, string assetName)
    {
        foreach (var rawLine in sha256Sums.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var sep = line.IndexOfAny([' ', '\t']);
            if (sep <= 0)
            {
                continue;
            }

            var hash = line[..sep].Trim();
            var name = line[(sep + 1)..].Trim().TrimStart('*');
            if (hash.Length == 64 && string.Equals(name, assetName, StringComparison.OrdinalIgnoreCase))
            {
                return hash.ToLowerInvariant();
            }
        }

        return null;
    }
}
