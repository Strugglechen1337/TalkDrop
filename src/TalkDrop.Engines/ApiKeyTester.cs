using System.Net.Http.Headers;
using TalkDrop.Core.Config;
using TalkDrop.Core.Net;

namespace TalkDrop.Engines;

/// <summary>Checks API keys with a cheap authenticated list-models call (no audio is sent).</summary>
public static class ApiKeyTester
{
    public static async Task<(bool Ok, string Message)> TestAsync(string engine, string apiKey, AppConfig config, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return (false, "Kein Key eingetragen.");
        }

        HttpRequestMessage request;
        switch (engine)
        {
            case EngineIds.OpenAi:
                var endpoint = new Uri(config.OpenAi.Endpoint);
                request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "/v1/models"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
                break;
            case EngineIds.Gemini:
                request = new HttpRequestMessage(HttpMethod.Get, config.Gemini.Endpoint.TrimEnd('/'));
                request.Headers.Add("x-goog-api-key", apiKey.Trim());
                break;
            case EngineIds.Claude:
                var claudeEndpoint = new Uri(config.PostProcess.ClaudeEndpoint);
                request = new HttpRequestMessage(HttpMethod.Get, new Uri(claudeEndpoint, "/v1/models"));
                request.Headers.Add("x-api-key", apiKey.Trim());
                request.Headers.Add("anthropic-version", "2023-06-01");
                break;
            default:
                return (false, $"Engine '{engine}' braucht keinen Key.");
        }

        try
        {
            using (request)
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(15));
                using var response = await Http.Shared.SendAsync(request, cts.Token).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    return (true, "Key funktioniert.");
                }

                var body = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
                return (false, $"HTTP {(int)response.StatusCode}: {ApiError.Extract(body)}");
            }
        }
        catch (OperationCanceledException)
        {
            return (false, "Zeitüberschreitung (Proxy/Firewall?).");
        }
        catch (HttpRequestException ex)
        {
            return (false, $"Verbindung fehlgeschlagen: {ex.Message}");
        }
    }
}
