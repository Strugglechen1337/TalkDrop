using System.Text.Json.Serialization;

namespace TalkDrop.Core.Config;

public sealed class AppConfig
{
    /// <summary>Dictation hotkey: modifiers + key, e.g. "Ctrl+Alt+Space", "Ctrl+Shift+D", "F9".</summary>
    public string Hotkey { get; set; } = "Ctrl+Alt+Space";

    /// <summary>"push-to-talk" (hold) or "toggle" (press to start, press to stop).</summary>
    public string Mode { get; set; } = RecordingModes.PushToTalk;

    /// <summary>Further global hotkeys. Empty string disables an action.</summary>
    public HotkeySettings Hotkeys { get; set; } = new();

    public OpenModeSettings OpenMode { get; set; } = new();

    public UiSettings Ui { get; set; } = new();

    /// <summary>RMS threshold (0..1) below which audio counts as silence; recordings without speech are skipped.</summary>
    public float SilenceThreshold { get; set; } = 0.005f;

    /// <summary>Microphone name as shown by Windows (empty = system default).</summary>
    public string Microphone { get; set; } = string.Empty;

    public InsertSettings Insert { get; set; } = new();

    public VoiceCommandSettings VoiceCommands { get; set; } = new();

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

    /// <summary>Replacements and text blocks, one "gesprochen = geschrieben" per entry (\n = line break).</summary>
    public List<string> Replacements { get; set; } = [];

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

public sealed class HotkeySettings
{
    /// <summary>Hands-free mode: press once, TalkDrop listens and inserts text after each pause.</summary>
    public string OpenMode { get; set; } = "Ctrl+Alt+L";

    /// <summary>Only active while recording/listening; discards the current recording.</summary>
    public string Cancel { get; set; } = "Escape";

    public string PasteLast { get; set; } = "Ctrl+Alt+V";

    public string CycleEngine { get; set; } = "Ctrl+Alt+E";

    public string ShowWindow { get; set; } = "Ctrl+Alt+T";

    /// <summary>Cycles the dictation style (normal → corrected → ticket → mail → bullets → custom).</summary>
    public string CycleStyle { get; set; } = "Ctrl+Alt+M";

    /// <summary>Rewrites the currently selected text using the active style (or "Korrigiert" if Normal).</summary>
    public string RewriteSelection { get; set; } = "Ctrl+Alt+R";
}

public sealed class InsertSettings
{
    /// <summary>"auto" (type into remote sessions, paste elsewhere), "paste" or "type".</summary>
    public string Mode { get; set; } = InsertModes.Auto;

    /// <summary>Process names (without .exe) that get typed text in auto mode: Citrix, RDP, Hyper-V, VMware, AVD.</summary>
    public List<string> TypeInApps { get; set; } =
        ["wfica32", "CDViewer", "mstsc", "msrdc", "vmconnect", "vmware-view", "vmplayer", "vmware", "Windows365", "msrdcw"];

    /// <summary>Newline when typing: "shift-enter" (safe in chats) or "enter".</summary>
    public string TypedNewline { get; set; } = "shift-enter";
}

public static class InsertModes
{
    public const string Auto = "auto";
    public const string Paste = "paste";
    public const string Type = "type";
}

public sealed class VoiceCommandSettings
{
    /// <summary>"neue Zeile", "neuer Absatz", "Aufzählungspunkt" …</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Also convert spoken "Komma", "Punkt", "Fragezeichen" … (off: Whisper punctuates itself).</summary>
    public bool SpokenPunctuation { get; set; }
}

public sealed class OpenModeSettings
{
    /// <summary>Pause length that ends an utterance.</summary>
    public int SilenceMs { get; set; } = 900;

    public int MinSpeechMs { get; set; } = 400;

    /// <summary>Utterances are cut at this length (Whisper window is 30 s).</summary>
    public int MaxSegmentSeconds { get; set; } = 25;

    /// <summary>Insert a space between consecutive utterances.</summary>
    public bool AddSpace { get; set; } = true;

    /// <summary>Automatically stop listening after this many minutes without speech (0 = never).</summary>
    public int AutoStopMinutes { get; set; } = 10;

    /// <summary>Neural voice activity detection (Silero, CPU) instead of pure loudness – better in open offices.</summary>
    public bool UseSileroVad { get; set; } = true;

    /// <summary>Stop listening when Windows is locked.</summary>
    public bool StopOnLock { get; set; } = true;

    /// <summary>Do not listen while one of the <see cref="CallApps"/> uses the microphone.</summary>
    public bool PauseInCalls { get; set; } = true;

    /// <summary>Process or package names: Teams (new, classic), Teams in Citrix, Zoom, Webex.</summary>
    public List<string> CallApps { get; set; } =
        ["ms-teams", "MSTeams", "Teams", "HdxRtcEngine", "Zoom", "CiscoCollabHost", "Webex"];
}

public sealed class UiSettings
{
    /// <summary>Small floating status pill while recording/transcribing.</summary>
    public bool Overlay { get; set; } = true;

    /// <summary>Short sounds on start/stop.</summary>
    public bool Sounds { get; set; }

    /// <summary>Number of transcripts kept in memory (never written to disk).</summary>
    public int HistorySize { get; set; } = 20;

    /// <summary>"auto" (follow Windows), "light" or "dark".</summary>
    public string Theme { get; set; } = "auto";

    /// <summary>Check GitHub for new releases at startup.</summary>
    public bool CheckUpdates { get; set; } = true;
}

public sealed class NpuSettings
{
    /// <summary>Relative to the TalkDrop base dir, or absolute. Each model variant gets a sub folder.</summary>
    public string ModelDir { get; set; } = "models/npu";

    /// <summary>"base" (fastest), "small" (default), "turbo" (Whisper Large-V3-Turbo, best German).</summary>
    public string ModelVariant { get; set; } = "small";

    /// <summary>Optional download URL overrides; empty = built-in Qualcomm AI Hub URLs for the variant.</summary>
    public List<string> ModelUrls { get; set; } = [];

    /// <summary>Show a live transcript preview in the overlay while recording (NPU only).</summary>
    public bool LivePreview { get; set; } = true;

    /// <summary>Feeds the vocabulary list as Whisper prompt (&lt;|startofprev|&gt;) to bias spellings.</summary>
    public bool UseVocabularyPrompt { get; set; } = true;

    /// <summary>QNN HTP performance mode: burst, sustained_high_performance, balanced, power_saver …</summary>
    public string PerformanceMode { get; set; } = "burst";

    /// <summary>Load the model at startup so the first dictation is fast.</summary>
    public bool Preload { get; set; } = true;

    /// <summary>Zero-copy CPU/NPU buffers (QNN HTP shared memory); falls back automatically if unavailable.</summary>
    public bool SharedMemory { get; set; } = true;
}

public sealed class PostProcessSettings
{
    /// <summary>Kept for old configs; the active style decides.</summary>
    public bool Enabled { get; set; }

    /// <summary>"normal" (no rewrite), "corrected", "prose", "ticket", "mail", "bullets", "custom".</summary>
    public string Style { get; set; } = DictationStyles.Normal;

    /// <summary>When true, automatically switches back to <see cref="DefaultStyle"/> after a dictation or selection rewrite.</summary>
    public bool ResetToDefaultAfterUse { get; set; }

    /// <summary>Target style used when <see cref="ResetToDefaultAfterUse"/> is enabled.</summary>
    public string DefaultStyle { get; set; } = DictationStyles.Corrected;

    /// <summary>Styles for certain programs, one "process = style" per entry, e.g. "outlook = E-Mail".</summary>
    public List<string> AppStyles { get; set; } = [];

    /// <summary>"openai", "gemini" or "claude" – uses the API key of that provider.</summary>
    public string Provider { get; set; } = EngineIds.OpenAi;

    public const string DefaultOpenAiModel = "gpt-5.4-mini";

    public const string DefaultClaudeModel = "claude-haiku-5-5";

    public string OpenAiModel { get; set; } = DefaultOpenAiModel;

    public string OpenAiEndpoint { get; set; } = "https://api.openai.com/v1/chat/completions";

    public string GeminiModel { get; set; } = "gemini-flash-latest";

    public string ClaudeModel { get; set; } = DefaultClaudeModel;

    public string ClaudeEndpoint { get; set; } = "https://api.anthropic.com/v1/messages";

    public string CustomPrompt { get; set; } =
        "Formuliere den diktierten Text sauber und professionell auf Deutsch. Behalte alle Fakten bei, erfinde nichts.";

    /// <summary>Copy with another style, for a single dictation.</summary>
    public PostProcessSettings WithStyle(string style)
    {
        var copy = (PostProcessSettings)MemberwiseClone();
        copy.Style = style;
        return copy;
    }
}

public static class DictationStyles
{
    public const string Normal = "normal";
    public const string Corrected = "corrected";
    public const string Prose = "prose";
    public const string Ticket = "ticket";
    public const string Mail = "mail";
    public const string Bullets = "bullets";
    public const string Custom = "custom";

    public static readonly string[] All = [Normal, Corrected, Prose, Ticket, Mail, Bullets, Custom];

    public static string Label(string style) => style switch
    {
        Corrected => "Korrigiert",
        Prose => "Fließtext",
        Ticket => "Ticket-Eintrag",
        Mail => "E-Mail",
        Bullets => "Stichpunkte",
        Custom => "Eigener Prompt",
        _ => "Normal",
    };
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
    public const string Claude = "claude";
    public const string Local = "local";
    public const string Npu = "npu";
}
