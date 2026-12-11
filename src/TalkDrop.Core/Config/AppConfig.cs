using System.Text.Json.Serialization;

namespace TalkDrop.Core.Config;

public sealed class AppConfig
{
    /// <summary>Modifiers + key, e.g. "Ctrl+Alt+Space", "Ctrl+Shift+D", "F9".</summary>
    public string Hotkey { get; set; } = "Ctrl+Alt+Space";

    /// <summary>"push-to-talk" (hold) or "toggle" (press to start, press to stop).</summary>
    public string Mode { get; set; } = RecordingModes.PushToTalk;

    /// <summary>ISO 639-1 language code.</summary>
    public string Language { get; set; } = "de";

    /// <summary>"openai", "gemini" (Phase 1), "local" (Phase 2), "npu" (Phase 3).</summary>
    public string Engine { get; set; } = EngineIds.OpenAi;

    [JsonPropertyName("openai")]
    public OpenAiSettings OpenAi { get; set; } = new();

    public GeminiSettings Gemini { get; set; } = new();

    public LocalSettings Local { get; set; } = new();

    public List<string> Vocabulary { get; set; } =
        ["Citrix", "NetScaler", "StoreFront", "FSLogix", "PVS", "VDA", "Active Directory"];

    public PostProcessSettings PostProcess { get; set; } = new();

    /// <summary>Debug only: keep the last recording as last.wav in the base dir.</summary>
    public bool KeepAudio { get; set; }

    /// <summary>Safety cap; OpenAI accepts at most 25 MB (~13 min at 16 kHz mono).</summary>
    public int MaxRecordingSeconds { get; set; } = 600;
}

public sealed class OpenAiSettings
{
    public string Model { get; set; } = "gpt-transcribe";

    public string Endpoint { get; set; } = "https://api.openai.com/v1/audio/transcriptions";
}

public sealed class GeminiSettings
{
    public string Model { get; set; } = "gemini-flash-latest";

    public string Endpoint { get; set; } = "https://generativelanguage.googleapis.com/v1beta/models";
}

public sealed class LocalSettings
{
    public string Model { get; set; } = "models/ggml-small-q5_1.bin";

    public int Threads { get; set; } = 8;
}

public sealed class PostProcessSettings
{
    public bool Enabled { get; set; }

    public string Style { get; set; } = "ticket";
}

public static class RecordingModes
{
    public const string PushToTalk = "push-to-talk";
    public const string Toggle = "toggle";
}

public static class EngineIds
{
    public const string OpenAi = "openai";
    public const string Gemini = "gemini";
    public const string Local = "local";
    public const string Npu = "npu";
}
