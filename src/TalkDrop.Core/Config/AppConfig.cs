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

    /// <summary>"openai", "gemini" (cloud) or "npu" (local, Snapdragon Hexagon NPU).</summary>
    public string Engine { get; set; } = EngineIds.Npu;

    [JsonPropertyName("openai")]
    public OpenAiSettings OpenAi { get; set; } = new();

    public GeminiSettings Gemini { get; set; } = new();

    public LocalSettings Local { get; set; } = new();

    public NpuSettings Npu { get; set; } = new();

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

public sealed class NpuSettings
{
    /// <summary>Relative to the TalkDrop base dir, or absolute.</summary>
    public string ModelDir { get; set; } = "models/npu";

    /// <summary>
    /// Tried in order. Qualcomm AI Hub assets built with QAIRT 2.42 / ONNX Runtime 1.24.1,
    /// matching the bundled Microsoft.ML.OnnxRuntime.QNN 1.24.x.
    /// </summary>
    public List<string> ModelUrls { get; set; } =
    [
        "https://qaihub-public-assets.s3.us-west-2.amazonaws.com/qai-hub-models/models/whisper_small/releases/v0.48.0/whisper_small-precompiled_qnn_onnx-float-qualcomm_snapdragon_x2_elite.zip",
        "https://qaihub-public-assets.s3.us-west-2.amazonaws.com/qai-hub-models/models/whisper_base/releases/v0.48.0/whisper_base-precompiled_qnn_onnx-float-qualcomm_snapdragon_x2_elite.zip",
    ];

    /// <summary>Feeds the vocabulary list as Whisper prompt (&lt;|startofprev|&gt;) to bias spellings.</summary>
    public bool UseVocabularyPrompt { get; set; } = true;

    /// <summary>QNN HTP performance mode: burst, sustained_high_performance, balanced, power_saver …</summary>
    public string PerformanceMode { get; set; } = "burst";

    /// <summary>Load the model at startup so the first dictation is fast.</summary>
    public bool Preload { get; set; } = true;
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
