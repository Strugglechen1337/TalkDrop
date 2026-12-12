using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;
using TalkDrop.Core.Abstractions;
using TalkDrop.Core.Config;

namespace TalkDrop.Engines;

/// <summary>
/// OpenAI POST /v1/audio/transcriptions (multipart/form-data).
/// </summary>
public sealed class OpenAiTranscriber : ITranscriber
{
    private readonly HttpClient _http;
    private readonly OpenAiSettings _settings;
    private readonly string _apiKey;

    public OpenAiTranscriber(HttpClient http, OpenAiSettings settings, string apiKey)
    {
        _http = http;
        _settings = settings;
        _apiKey = apiKey;
    }

    public string Id => EngineIds.OpenAi;

    public bool IsCloud => true;

    public async Task<TranscriptionResult> TranscribeAsync(TranscriptionRequest request, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();

        using var form = BuildForm(_settings.Model, request);
        using var msg = new HttpRequestMessage(HttpMethod.Post, _settings.Endpoint) { Content = form };
        msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

        using var response = await _http.SendAsync(msg, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new TranscriptionException($"OpenAI HTTP {(int)response.StatusCode}: {ApiError.Extract(body)}");
        }

        using var doc = JsonDocument.Parse(body);
        var text = doc.RootElement.TryGetProperty("text", out var t) ? t.GetString() ?? string.Empty : string.Empty;
        return new TranscriptionResult(text, sw.Elapsed, Id);
    }

    /// <summary>
    /// gpt-transcribe uses keyword hints (keywords[]) and language hints (languages[], replaces "language")
    /// plus free context in "prompt". Older models (gpt-4o-*-transcribe, whisper-1) take "language" and "prompt".
    /// </summary>
    internal static MultipartFormDataContent BuildForm(string model, TranscriptionRequest request)
    {
        var form = new MultipartFormDataContent();
        var audio = new ByteArrayContent(request.WavPcm16kMono.ToArray());
        audio.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(audio, "file", "audio.wav");
        form.Add(new StringContent(model), "model");

        if (IsGptTranscribe(model))
        {
            form.Add(new StringContent("Diktat im Arbeitsalltag (E-Mails, Tickets, Notizen), Fachsprache IT-Infrastruktur."), "prompt");
            if (!string.IsNullOrWhiteSpace(request.Language))
            {
                form.Add(new StringContent(request.Language.Trim().ToLowerInvariant()), "languages[]");
            }

            foreach (var keyword in SanitizeKeywords(request.Vocabulary))
            {
                form.Add(new StringContent(keyword), "keywords[]");
            }

            return form;
        }

        form.Add(new StringContent("json"), "response_format");
        if (!string.IsNullOrWhiteSpace(request.Language))
        {
            form.Add(new StringContent(request.Language), "language");
        }

        if (request.Vocabulary.Count > 0)
        {
            // The prompt biases recognition toward these spellings.
            form.Add(new StringContent("Fachbegriffe: " + string.Join(", ", request.Vocabulary) + "."), "prompt");
        }

        return form;
    }

    internal static bool IsGptTranscribe(string model) =>
        model.StartsWith("gpt-transcribe", StringComparison.OrdinalIgnoreCase);

    /// <summary>The API rejects the whole request if a keyword contains &lt;, &gt;, CR or LF.</summary>
    internal static IEnumerable<string> SanitizeKeywords(IEnumerable<string> vocabulary) =>
        vocabulary
            .Select(k => new string(k.Where(c => c is not ('<' or '>' or '\r' or '\n')).ToArray()).Trim())
            .Where(k => k.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(100);
}
