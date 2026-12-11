using System.Text.Json;
using TalkDrop.Core;
using TalkDrop.Core.Net;

namespace TalkDrop.App;

/// <summary>Looks for a newer GitHub release (no data is sent except the request itself).</summary>
internal static class UpdateChecker
{
    private const string LatestRelease = "https://api.github.com/repos/Strugglechen1337/TalkDrop/releases/latest";

    public static async Task<(string Version, string Url)?> CheckAsync(string currentVersion, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestRelease);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await Http.Shared.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                return null; // 404 = no release published yet
            }

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? string.Empty;
            var url = doc.RootElement.GetProperty("html_url").GetString() ?? "https://github.com/Strugglechen1337/TalkDrop/releases";
            return IsNewer(tag, currentVersion) ? (tag.TrimStart('v', 'V'), url) : null;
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
}
