using TalkDrop.Core.Config;
using TalkDrop.Core.Security;

namespace TalkDrop.App;

internal enum AppState
{
    Idle,
    Recording,
    Listening,
    Transcribing,
    Loading,
    Error,
}

internal sealed record HistoryEntry(DateTime Time, string Text, string Engine, double AudioSeconds, double ProcessingSeconds, string? RawText = null);

/// <summary>What the main window needs from the running app (also implemented by a demo controller for screenshots).</summary>
internal interface IAppController
{
    AppConfig Config { get; }

    SecretStore Secrets { get; }

    AppState State { get; }

    string StatusText { get; }

    bool OpenModeActive { get; }

    IReadOnlyList<HistoryEntry> History { get; }

    IReadOnlyList<string> HotkeyErrors { get; }

    string NpuStatus { get; }

    /// <summary>Recordings that could not be transcribed and are waiting in memory.</summary>
    int FailedCount { get; }

    /// <summary>Audio file transcription: is it running, how far is it, what is there so far.</summary>
    bool FileBusy { get; }

    string FileStatus { get; }

    string FileText { get; }

    /// <summary>Set when a newer GitHub release exists, e.g. "Version 0.3.0 ist verfügbar".</summary>
    string? UpdateInfo { get; }

    string? UpdateUrl { get; }

    bool UpdateAvailable { get; }

    bool UpdateBusy { get; }

    event Action? Changed;

    void ToggleDictation();

    void ToggleOpenMode();

    void SwitchStyle(string style);

    void SwitchEngine(string engineId);

    void PreviewOverlay(string themeMode);

    void ReplaceConfig(AppConfig config);

    void ApplyConfig();

    Task DownloadNpuModelAsync();

    Task CheckForUpdatesManualAsync();

    Task InstallUpdateAsync();

    void SuspendHotkeys(bool suspend);

    Task RetryFailedAsync();

    void DiscardFailed();

    Task TranscribeFileAsync(string path);

    void CancelFile();

    void ClearHistory();

    void OpenFolder(string path);
}
