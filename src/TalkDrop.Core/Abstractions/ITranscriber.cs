namespace TalkDrop.Core.Abstractions;

/// <summary>
/// A speech-to-text engine. Implementations live in TalkDrop.Engines.
/// </summary>
public interface ITranscriber
{
    /// <summary>Config key, e.g. "openai", "gemini", "local", "npu".</summary>
    string Id { get; }

    /// <summary>True if audio leaves the device (shown in the tray as "Cloud aktiv").</summary>
    bool IsCloud { get; }

    Task<TranscriptionResult> TranscribeAsync(TranscriptionRequest request, CancellationToken cancellationToken);
}

/// <param name="WavPcm16kMono">Complete WAV file (16 kHz, mono, 16-bit PCM), in memory only.</param>
/// <param name="Language">ISO 639-1, e.g. "de".</param>
/// <param name="Vocabulary">Domain terms to bias recognition.</param>
public sealed record TranscriptionRequest(
    ReadOnlyMemory<byte> WavPcm16kMono,
    string Language,
    IReadOnlyList<string> Vocabulary);

public sealed record TranscriptionResult(string Text, TimeSpan Duration, string EngineId);
