using TalkDrop.Core.Abstractions;

namespace TalkDrop.Engines;

/// <summary>
/// OpenAI POST /v1/audio/transcriptions (multipart). Phase 1.
/// </summary>
public sealed class OpenAiTranscriber : ITranscriber
{
    public string Id => "openai";

    public bool IsCloud => true;

    public Task<TranscriptionResult> TranscribeAsync(TranscriptionRequest request, CancellationToken cancellationToken)
    {
        // TODO Phase 1:
        // - HttpClient with system proxy + DefaultCredentials
        // - multipart: file (audio.wav), model (config), language, prompt (vocabulary joined)
        // - API key from SecretStore (DPAPI), never logged
        throw new NotImplementedException();
    }
}
