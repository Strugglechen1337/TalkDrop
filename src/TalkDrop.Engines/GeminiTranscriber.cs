using System.Diagnostics;
using System.Text;
using System.Text.Json;
using TalkDrop.Core.Abstractions;
using TalkDrop.Core.Config;

namespace TalkDrop.Engines;

/// <summary>
/// Gemini generateContent with inline audio (requests must stay under 20 MB).
/// Gemini is an LLM, not a pure STT model, so the prompt insists on a verbatim transcript.
/// </summary>
public sealed class GeminiTranscriber : ITranscriber
{
    private readonly HttpClient _http;
    private readonly GeminiSettings _settings;
    private readonly string _apiKey;

    public GeminiTranscriber(HttpClient http, GeminiSettings settings, string apiKey)
    {
        _http = http;
        _settings = settings;
        _apiKey = apiKey;
    }

    public string Id => EngineIds.Gemini;

    public bool IsCloud => true;

    public async Task<TranscriptionResult> TranscribeAsync(TranscriptionRequest request, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();

        var prompt = new StringBuilder()
            .Append("Transkribiere die Audioaufnahme wörtlich in der Sprache '").Append(request.Language).Append("'. ")
            .Append("Gib ausschließlich den transkribierten Text zurück, ohne Einleitung, Kommentar, Anführungszeichen oder Zeitstempel. ")
            .Append("Setze sinnvolle Satzzeichen. Formuliere nichts um und ergänze nichts.");
        if (request.Vocabulary.Count > 0)
        {
            prompt.Append(" Verwende diese Schreibweisen für Fachbegriffe: ").Append(string.Join(", ", request.Vocabulary)).Append('.');
        }

        var payload = new
        {
            contents = new[]
            {
                new
                {
                    parts = new object[]
                    {
                        new { text = prompt.ToString() },
                        new
                        {
                            inline_data = new
                            {
                                mime_type = "audio/wav",
                                data = Convert.ToBase64String(request.WavPcm16kMono.Span),
                            },
                        },
                    },
                },
            },
            generationConfig = new { temperature = 0 },
        };

        var url = $"{_settings.Endpoint.TrimEnd('/')}/{Uri.EscapeDataString(_settings.Model)}:generateContent";
        using var msg = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };
        msg.Headers.Add("x-goog-api-key", _apiKey);

        using var response = await _http.SendAsync(msg, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new TranscriptionException($"Gemini HTTP {(int)response.StatusCode}: {ApiError.Extract(body)}");
        }

        return new TranscriptionResult(ExtractText(body), sw.Elapsed, Id);
    }

    internal static string ExtractText(string body)
    {
        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
        {
            return string.Empty;
        }

        if (candidates[0].TryGetProperty("finishReason", out var reason) && reason.GetString() is { } r && r != "STOP")
        {
            throw new TranscriptionException($"Gemini hat die Aufnahme nicht vollständig erkannt ({r}).");
        }

        var sb = new StringBuilder();
        if (candidates[0].TryGetProperty("content", out var content) &&
            content.TryGetProperty("parts", out var parts))
        {
            foreach (var part in parts.EnumerateArray())
            {
                if (part.TryGetProperty("text", out var text))
                {
                    sb.Append(text.GetString());
                }
            }
        }

        return sb.ToString().Trim();
    }
}
