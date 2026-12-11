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

        using var form = new MultipartFormDataContent();
        var audio = new ByteArrayContent(request.WavPcm16kMono.ToArray());
        audio.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(audio, "file", "audio.wav");
        form.Add(new StringContent(_settings.Model), "model");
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
}
