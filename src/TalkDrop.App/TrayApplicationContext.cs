using System.Diagnostics;
using System.Media;
using TalkDrop.App.Hotkeys;
using TalkDrop.App.Ui;
using TalkDrop.Core;
using TalkDrop.Core.Abstractions;
using TalkDrop.Core.Audio;
using TalkDrop.Core.Config;
using TalkDrop.Core.Security;
using TalkDrop.Core.Text;
using TalkDrop.Engines;
using TalkDrop.Engines.Npu;
using TalkDrop.Engines.Vad;
using TalkDrop.PostProcess;

namespace TalkDrop.App;

/// <summary>
/// The running app: tray icon, global hotkeys, recorder, hands-free mode and the transcription pipeline
/// (record → trim silence → engine → clean → history → paste). Implements <see cref="IAppController"/> for the main window.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext, IAppController
{
    private static readonly TimeSpan MinDuration = TimeSpan.FromMilliseconds(300);
    private const int MaxFailedRecordings = 10;
    private static readonly string[] EngineOrder = [EngineIds.Npu, EngineIds.OpenAi, EngineIds.Gemini];

    private readonly NotifyIcon _tray;
    private readonly HotkeyManager _hotkeys = new();
    private readonly WaveInRecorder _recorder = new();
    private readonly RecordingOverlay _overlay = new();
    private readonly SemaphoreSlim _pipeline = new(1, 1);
    private readonly System.Windows.Forms.Timer _maxTimer = new();
    private readonly System.Windows.Forms.Timer _openTimer = new() { Interval = 100 };
    private readonly System.Windows.Forms.Timer _previewTimer = new() { Interval = 1000 };
    private readonly List<HistoryEntry> _history = new();
    private readonly List<string> _hotkeyErrors = new();

    /// <summary>Recordings whose transcription failed. Kept in memory only, until they are sent again.</summary>
    private readonly List<short[]> _failed = new();

    private readonly ToolStripMenuItem _statusItem = new() { Enabled = false };
    private readonly ToolStripMenuItem _dictateItem = new("Diktat starten");
    private readonly ToolStripMenuItem _openItem = new("Offener Modus");
    private readonly ToolStripMenuItem _engineMenu = new("Engine");
    private readonly ToolStripMenuItem _styleMenu = new("Stil");
    private readonly ToolStripMenuItem _historyMenu = new("Verlauf");
    private readonly ToolStripMenuItem _downloadItem = new("NPU-Modell herunterladen");
    private readonly ToolStripMenuItem _retryItem = new("Aufnahme erneut senden") { Visible = false };
    private readonly ToolStripMenuItem _updateItem = new("Update installieren …") { Visible = false };

    private CancellationTokenSource _cts = new();
    private MainWindow? _window;
    private SpeechSegmenter? _segmenter;
    private UpdateRelease? _pendingUpdate;
    private bool _updateBusy;
    private DateTime _lastSpeech;
    private DateTime _errorUntil;
    private string _lastError = string.Empty;
    private int _transcribing;
    private int _openInserted;
    private bool _openMode;
    private bool _npuLoading;
    private bool _downloading;
    private bool _previewRunning;
    private bool _rewriting;
    private bool _retrying;
    private string? _lastText;
    private SileroVad? _vad;

    public TrayApplicationContext(AppConfig config, bool firstRun)
    {
        Log.Cleanup();
        Config = config;
        Secrets = new SecretStore(AppPaths.SecretsFile);

        foreach (var id in EngineOrder)
        {
            var item = new ToolStripMenuItem(EngineLabel(id)) { Tag = id };
            item.Click += (_, _) => SwitchEngine(id);
            _engineMenu.DropDownItems.Add(item);
        }

        foreach (var style in DictationStyles.All)
        {
            var item = new ToolStripMenuItem(DictationStyles.Label(style)) { Tag = style };
            item.Click += (_, _) => SwitchStyle(style);
            _styleMenu.DropDownItems.Add(item);
        }

        _dictateItem.Click += (_, _) => ToggleDictation();
        _openItem.Click += (_, _) => ToggleOpenMode();
        _downloadItem.Click += async (_, _) => await DownloadNpuModelAsync();
        _retryItem.Click += async (_, _) => await RetryFailedAsync();
        _updateItem.Click += async (_, _) => await InstallUpdateAsync();

        var menu = new ContextMenuStrip { Font = Theme.Body };
        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("TalkDrop öffnen", null, (_, _) => ShowMainWindow());
        menu.Items.Add(_dictateItem);
        menu.Items.Add(_openItem);
        menu.Items.Add(_retryItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_engineMenu);
        menu.Items.Add(_styleMenu);
        menu.Items.Add(_downloadItem);
        menu.Items.Add(_historyMenu);
        menu.Items.Add(_updateItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Beenden", null, (_, _) => ExitThread());
        menu.Opening += (_, _) => RebuildHistoryMenu();

        _tray = new NotifyIcon { ContextMenuStrip = menu, Visible = true, Icon = TrayIcons.For(TrayState.Ready), Text = "TalkDrop" };
        _tray.DoubleClick += (_, _) => ShowMainWindow();
        _tray.BalloonTipClicked += (_, _) =>
        {
            if (_pendingUpdate is not null)
            {
                ShowMainWindow();
                _window?.Navigate("info");
            }
        };

        _hotkeys.Pressed += OnHotkey;
        _hotkeys.DictateReleased += OnDictateReleased;
        _maxTimer.Tick += (_, _) =>
        {
            Log.Warn("Max recording length reached");
            StopAndTranscribe(TextInserter.CurrentWindow());
        };
        _openTimer.Tick += (_, _) => OpenModeTick();
        _previewTimer.Tick += (_, _) => PreviewTick();
        Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;

        ApplyConfig();
        _ = CheckForUpdatesAsync();
        Log.Info($"Started {MainWindow.AppVersion}. BaseDir={AppPaths.BaseDir} Portable={AppPaths.IsPortable} Arch={System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");

        if (firstRun)
        {
            ShowMainWindow();
        }
        else if (Config.Engine is EngineIds.OpenAi or EngineIds.Gemini && !Secrets.Has(Config.Engine))
        {
            _tray.ShowBalloonTip(5000, "TalkDrop", "Noch kein API-Key hinterlegt. Doppelklick auf das Tray-Icon öffnet TalkDrop.", ToolTipIcon.Info);
        }
    }

    // ================================================================ IAppController

    public AppConfig Config { get; private set; }

    public SecretStore Secrets { get; }

    public AppState State { get; private set; } = AppState.Idle;

    public string StatusText { get; private set; } = string.Empty;

    public bool OpenModeActive => _openMode;

    public IReadOnlyList<HistoryEntry> History => _history;

    public IReadOnlyList<string> HotkeyErrors => _hotkeyErrors;

    public string? UpdateInfo { get; private set; }

    public string? UpdateUrl { get; private set; }

    public bool UpdateAvailable => _pendingUpdate is { CanInstall: true };

    public bool UpdateBusy => _updateBusy;

    public event Action? Changed;

    public string NpuStatus
    {
        get
        {
            var dir = Path.GetFullPath(NpuModelStore.ResolveDirectory(Config.Npu));
            if (_downloading)
            {
                return "Modell wird heruntergeladen …";
            }

            var files = SafeFind(dir);
            if (files is null)
            {
                return $"Kein Modell installiert.\nOrdner: {dir}";
            }

            var variant = NpuModelStore.GetVariant(Config.Npu.ModelVariant);
            var loaded = TranscriberFactory.LoadedNpu;
            var runtime = _npuLoading
                ? "wird geladen …"
                : loaded is null ? "nicht geladen (lädt beim ersten Diktat)" : $"geladen, Zero-Copy {(loaded.UsesSharedMemory ? "aktiv" : "aus")}";
            return $"Modell: {variant.Label} (Snapdragon NPU)\nStatus: {runtime}\nOrdner: {dir}";
        }
    }

    public void ToggleDictation()
    {
        if (_openMode)
        {
            StopOpenMode(flush: true);
            return;
        }

        if (_recorder.IsRecording)
        {
            // Started from the tray menu or main window: the user still has to click into the target.
            StopAndTranscribe(target: null);
        }
        else
        {
            StartRecording();
        }
    }

    // Called from the tray menu or main window, which are not where the text belongs: no window check.
    public void ToggleOpenMode() => ToggleOpenMode(target: null);

    private void ToggleOpenMode(IntPtr? target)
    {
        if (_openMode)
        {
            StopOpenMode(flush: true, target);
        }
        else
        {
            StartOpenMode();
        }
    }

    public void ApplyConfig()
    {
        _hotkeyErrors.Clear();
        var actions = new Dictionary<HotkeyAction, HotkeyDefinition>();
        HotkeyDefinition? pushToTalk = null;

        if (HotkeyDefinition.TryParse(Config.Hotkey, out var dictate, out var error))
        {
            if (Config.Mode == RecordingModes.Toggle)
            {
                actions[HotkeyAction.Dictate] = dictate;
            }
            else
            {
                pushToTalk = dictate;
            }
        }
        else
        {
            _hotkeyErrors.Add($"Diktat-Hotkey ungültig: {error}");
        }

        AddOptional(actions, HotkeyAction.OpenMode, Config.Hotkeys.OpenMode);
        AddOptional(actions, HotkeyAction.PasteLast, Config.Hotkeys.PasteLast);
        AddOptional(actions, HotkeyAction.CycleEngine, Config.Hotkeys.CycleEngine);
        AddOptional(actions, HotkeyAction.ShowWindow, Config.Hotkeys.ShowWindow);
        AddOptional(actions, HotkeyAction.CycleStyle, Config.Hotkeys.CycleStyle);
        AddOptional(actions, HotkeyAction.RewriteSelection, Config.Hotkeys.RewriteSelection);
        HotkeyDefinition.TryParseOptional(Config.Hotkeys.Cancel, out var cancel, out _);

        _hotkeyErrors.AddRange(_hotkeys.Apply(actions, pushToTalk, cancel));
        foreach (var e in _hotkeyErrors)
        {
            Log.Warn(e);
        }

        foreach (ToolStripMenuItem item in _engineMenu.DropDownItems)
        {
            item.Checked = (string?)item.Tag == Config.Engine;
        }

        var previousTheme = Theme.CurrentMode;
        Theme.Initialize(Config.Ui.Theme);

        _recorder.DeviceName = Config.Microphone;
        TrimHistory();
        UpdateState();
        _ = PreloadNpuAsync();

        if (Theme.CurrentMode != previousTheme && _window is { IsDisposed: false } oldWin)
        {
            oldWin.Close();
            ShowMainWindow();
            _window?.Navigate("general");
        }
    }

    public void ReplaceConfig(AppConfig config)
    {
        Config = config;
        TranscriberFactory.ReleaseNpu();
        ConfigStore.Save(Config);
        ApplyConfig();
    }

    public void PreviewOverlay(string themeMode)
    {
        Theme.Initialize(themeMode);
        var label = themeMode switch
        {
            "cyberpunk" => "Cyberpunk (Neon)",
            "matrix" => "Matrix (Terminal)",
            "synthwave" => "Synthwave (Sunset)",
            "dark" => "Dunkel",
            "light" => "Hell",
            _ => "Wie Windows",
        };
        _overlay.ShowToast($"Design: {label}", Theme.Accent, durationMs: 2200);
    }

    public async Task DownloadNpuModelAsync()
    {
        if (_downloading)
        {
            return;
        }

        _downloading = true;
        _downloadItem.Enabled = false;
        UpdateState();
        try
        {
            TranscriberFactory.ReleaseNpu();
            var progress = new Progress<string>(text =>
            {
                _tray.Text = Truncate("TalkDrop – " + text);
                _window?.SetNpuProgress(text);
            });
            await NpuModelStore.DownloadAsync(Config.Npu, progress, CancellationToken.None);
            _tray.ShowBalloonTip(4000, "TalkDrop", "NPU-Modell installiert.", ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            ShowError("Download fehlgeschlagen", ex);
        }
        finally
        {
            _downloading = false;
            _downloadItem.Enabled = true;
            UpdateState();
        }

        if (Config.Engine != EngineIds.Npu)
        {
            SwitchEngine(EngineIds.Npu);
        }
        else
        {
            await PreloadNpuAsync();
        }
    }

    public void SuspendHotkeys(bool suspend) => _hotkeys.Suspend(suspend);

    public void ClearHistory()
    {
        _history.Clear();
        _lastText = null;
        _failed.Clear();
        UpdateState();
    }

    public void OpenFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn($"Explorer failed: {ex.Message}");
        }
    }

    // ================================================================ hotkeys

    private void OnHotkey(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.Dictate:
                if (_openMode)
                {
                    StopOpenMode(flush: true, TextInserter.CurrentWindow());
                }
                else if (Config.Mode == RecordingModes.Toggle && _recorder.IsRecording)
                {
                    StopAndTranscribe(TextInserter.CurrentWindow());
                }
                else
                {
                    StartRecording();
                }

                break;
            case HotkeyAction.OpenMode:
                ToggleOpenMode(TextInserter.CurrentWindow());
                break;
            case HotkeyAction.Cancel:
                CancelAll();
                break;
            case HotkeyAction.PasteLast:
                if (_lastText is { } last)
                {
                    _ = InsertSafeAsync(last, TextInserter.CurrentWindow());
                }

                break;
            case HotkeyAction.CycleEngine:
                var nextIdx = (Array.IndexOf(EngineOrder, Config.Engine) + 1) % EngineOrder.Length;
                var next = EngineOrder[nextIdx];
                SwitchEngine(next);
                _overlay.ShowToast($"Engine: {EngineLabel(next)}", Color.FromArgb(56, 189, 248), nextIdx, EngineOrder.Length);
                break;
            case HotkeyAction.ShowWindow:
                ShowMainWindow();
                break;
            case HotkeyAction.CycleStyle:
                var styles = DictationStyles.All;
                var nextStyle = styles[(Array.IndexOf(styles, Config.PostProcess.Style) + 1) % styles.Length];
                SwitchStyle(nextStyle);
                break;
            case HotkeyAction.RewriteSelection:
                _ = RewriteSelectionAsync();
                break;
        }
    }

    private void OnDictateReleased()
    {
        if (Config.Mode == RecordingModes.PushToTalk && _recorder.IsRecording && !_openMode)
        {
            StopAndTranscribe(TextInserter.CurrentWindow());
        }
    }

    private void AddOptional(Dictionary<HotkeyAction, HotkeyDefinition> actions, HotkeyAction action, string text)
    {
        if (!HotkeyDefinition.TryParseOptional(text, out var definition, out var error))
        {
            _hotkeyErrors.Add($"{action}: {error}");
            return;
        }

        if (definition is not null)
        {
            actions[action] = definition.Value;
        }
    }

    // ================================================================ dictation (push-to-talk / toggle)

    private void StartRecording()
    {
        if (_recorder.IsRecording || _openMode)
        {
            return;
        }

        try
        {
            _recorder.Start();
            _maxTimer.Interval = Math.Max(5, Config.MaxRecordingSeconds) * 1000;
            _maxTimer.Start();
            _hotkeys.SetCancelActive(true);
            Beep(start: true);
            if (Config.Engine == EngineIds.Npu && Config.Npu.LivePreview && TranscriberFactory.LoadedNpu is not null)
            {
                _previewTimer.Start();
            }

            UpdateState();
        }
        catch (Exception ex)
        {
            ShowError("Aufnahme fehlgeschlagen", ex);
        }
    }

    private void StopAndTranscribe(IntPtr? target)
    {
        if (!_recorder.IsRecording || _openMode)
        {
            return;
        }

        _maxTimer.Stop();
        StopPreview();
        Recording recording;
        try
        {
            recording = _recorder.Stop();
        }
        catch (Exception ex)
        {
            ShowError("Aufnahme fehlgeschlagen", ex);
            return;
        }
        finally
        {
            _hotkeys.SetCancelActive(_transcribing > 0);
        }

        Beep(start: false);
        if (recording.Duration < MinDuration)
        {
            UpdateState();
            return;
        }

        var pcm = SpeechDetector.ToShorts(recording.Wav.AsSpan(44));
        _ = TranscribeAndInsertAsync(pcm, fromOpenMode: false, target);
    }

    private void CancelAll()
    {
        Log.Info("Cancelled by user");
        _maxTimer.Stop();
        StopPreview();
        if (_openMode)
        {
            StopOpenMode(flush: false);
        }
        else if (_recorder.IsRecording)
        {
            _recorder.Stop();
        }

        _cts.Cancel();
        _cts.Dispose();
        _cts = new CancellationTokenSource();
        _hotkeys.SetCancelActive(false);
        UpdateState();
    }

    // ================================================================ hands-free ("open") mode

    private void StartOpenMode()
    {
        if (_recorder.IsRecording)
        {
            return;
        }

        try
        {
            var o = Config.OpenMode;
            ISpeechProbability? vad = null;
            if (o.UseSileroVad)
            {
                _vad ??= SileroVad.TryCreate();
                _vad?.Reset();
                vad = _vad;
            }

            _segmenter = new SpeechSegmenter(o.SilenceMs, o.MinSpeechMs, o.MaxSegmentSeconds * 1000, Config.SilenceThreshold, vad);
            _recorder.Start();
            _openMode = true;
            _openInserted = 0;
            _lastSpeech = DateTime.Now;
            _openTimer.Start();
            _hotkeys.SetCancelActive(true);
            Beep(start: true);
            Log.Info($"Open mode started (VAD: {(_segmenter.UsesNeuralVad ? "Silero" : "energy")})");
            UpdateState();
        }
        catch (Exception ex)
        {
            _openMode = false;
            ShowError("Offener Modus konnte nicht starten", ex);
        }
    }

    private void StopOpenMode(bool flush, IntPtr? target = null)
    {
        if (!_openMode)
        {
            return;
        }

        _openTimer.Stop();
        _openMode = false;
        try
        {
            var rest = _recorder.Stop();
            if (flush && _segmenter is not null)
            {
                foreach (var segment in _segmenter.Feed(SpeechDetector.ToShorts(rest.Wav.AsSpan(44))))
                {
                    _ = TranscribeAndInsertAsync(segment, fromOpenMode: true, target);
                }

                if (_segmenter.Flush() is { } last)
                {
                    _ = TranscribeAndInsertAsync(last, fromOpenMode: true, target);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Stopping open mode failed", ex);
        }

        _segmenter = null;
        _hotkeys.SetCancelActive(_transcribing > 0);
        Beep(start: false);
        Log.Info("Open mode stopped");
        UpdateState();
    }

    private void OpenModeTick()
    {
        if (!_openMode || _segmenter is null)
        {
            return;
        }

        var pcm = _recorder.DrainPcm();
        if (pcm.Length > 0)
        {
            foreach (var segment in _segmenter.Feed(SpeechDetector.ToShorts(pcm)))
            {
                _ = TranscribeAndInsertAsync(segment, fromOpenMode: true, TextInserter.CurrentWindow());
            }
        }

        if (_segmenter.InSpeech)
        {
            _lastSpeech = DateTime.Now;
        }

        var autoStop = Config.OpenMode.AutoStopMinutes;
        if (autoStop > 0 && DateTime.Now - _lastSpeech > TimeSpan.FromMinutes(autoStop))
        {
            StopOpenMode(flush: false);
            _tray.ShowBalloonTip(3000, "TalkDrop", $"Offener Modus nach {autoStop} min ohne Sprache beendet.", ToolTipIcon.Info);
        }
    }

    // ================================================================ pipeline

    /// <param name="target">Window that had the focus when the user finished speaking; null = no check.</param>
    /// <param name="insert">False when a failed recording is sent again: the text is only kept, not inserted.</param>
    /// <returns>The final text, or null if there is none (silence, cancelled, failed).</returns>
    private async Task<string?> TranscribeAndInsertAsync(short[] pcm, bool fromOpenMode, IntPtr? target, bool insert = true)
    {
        var speech = SpeechDetector.TrimSilence(pcm, Config.SilenceThreshold, out var peak);
        if (speech.Length == 0)
        {
            Log.Info($"No speech detected (peak RMS {peak:F4}, threshold {Config.SilenceThreshold:F4}) - skipped");
            UpdateState();
            return null;
        }

        var wav = WavWriter.FromPcm16(SpeechDetector.ToBytes(speech), WaveInRecorder.SampleRate, 1);
        var audioSeconds = speech.Length / (double)WaveInRecorder.SampleRate;
        if (Config.KeepAudio)
        {
            File.WriteAllBytes(Path.Combine(AppPaths.BaseDir, "last.wav"), wav);
        }

        var token = _cts.Token;
        string? notice = null;
        try
        {
            await _pipeline.WaitAsync(token);
        }
        catch (OperationCanceledException)
        {
            return null;
        }

        _transcribing++;
        _hotkeys.SetCancelActive(true);
        UpdateState();
        try
        {
            if (Config.Engine == EngineIds.Npu && TranscriberFactory.LoadedNpu is null)
            {
                _npuLoading = true;
                UpdateState();
            }

            var settings = Config;
            var secrets = Secrets;
            var engine = await Task.Run(() => TranscriberFactory.Create(settings, secrets), token);
            _npuLoading = false;
            UpdateState();

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(90));
            var result = await engine.TranscribeAsync(new TranscriptionRequest(wav, Config.Language, Config.Vocabulary), timeout.Token);

            var text = TranscriptCleaner.Clean(result.Text);
            Log.Info($"Transcribed {audioSeconds:F1}s via {result.EngineId} in {result.Duration.TotalMilliseconds:F0} ms, {text.Length} chars");
            if (text.Length == 0 || token.IsCancellationRequested)
            {
                return null;
            }

            text = VoiceCommands.Apply(text, Config.VoiceCommands.Enabled, Config.VoiceCommands.SpokenPunctuation);
            var rawText = text;
            var appliedStyle = false;
            if (Config.PostProcess.Style != DictationStyles.Normal)
            {
                _rewriting = true;
                UpdateState();
                try
                {
                    using var rewriteTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    rewriteTimeout.CancelAfter(TimeSpan.FromSeconds(45));
                    var sw = Stopwatch.StartNew();
                    text = await TextRewriter.RewriteAsync(text, Config.PostProcess, Secrets, rewriteTimeout.Token, Config.Vocabulary);
                    appliedStyle = true;
                    Log.Info($"Rewritten as {Config.PostProcess.Style} in {sw.ElapsedMilliseconds} ms");
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !token.IsCancellationRequested)
                {
                    // Never lose the dictation: insert the plain transcript instead.
                    ShowError("Stil konnte nicht angewendet werden – Originaltext eingefügt", ex);
                }
                finally
                {
                    _rewriting = false;
                }

                if (token.IsCancellationRequested)
                {
                    return null;
                }
            }

            // Remember the text before inserting it, so it survives a blocked clipboard or a window switch.
            var finalText = text.Trim();
            var engineBadge = appliedStyle
                ? $"{EngineShort(result.EngineId)} · {DictationStyles.Label(Config.PostProcess.Style)}"
                : EngineShort(result.EngineId);
            var original = appliedStyle && !string.Equals(rawText.Trim(), finalText, StringComparison.Ordinal)
                ? rawText.Trim()
                : null;
            AddHistory(new HistoryEntry(DateTime.Now, finalText, engineBadge, audioSeconds, result.Duration.TotalSeconds, original));

            if (insert)
            {
                var addSpace = fromOpenMode && Config.OpenMode.AddSpace && _openInserted > 0;
                notice = await TryInsertAsync(addSpace ? " " + text : text, target);
                if (fromOpenMode && notice is null)
                {
                    _openInserted++;
                }
            }

            if (!fromOpenMode)
            {
                MaybeResetStyleToDefault();
            }

            return finalText;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Log.Info("Transcription cancelled");
            return null;
        }
        catch (OperationCanceledException)
        {
            KeepFailed(pcm);
            ShowError("Zeitüberschreitung", new TimeoutException("Die Engine hat nicht innerhalb von 90 s geantwortet."), RetryHint);
            return null;
        }
        catch (Exception ex)
        {
            KeepFailed(pcm);
            ShowError("Transkription fehlgeschlagen", ex, RetryHint);
            return null;
        }
        finally
        {
            _npuLoading = false;
            _transcribing--;
            _pipeline.Release();
            if (_transcribing == 0 && !_recorder.IsRecording)
            {
                _hotkeys.SetCancelActive(false);
            }

            UpdateState();
            if (notice is not null)
            {
                ShowNotice(notice);
            }
        }
    }

    private const string RetryHint = "Die Aufnahme ist noch da: Rechtsklick auf das Tray-Symbol → „Aufnahme erneut senden“.";

    private void KeepFailed(short[] pcm)
    {
        _failed.Add(pcm);
        if (_failed.Count > MaxFailedRecordings)
        {
            _failed.RemoveAt(0);
        }
    }

    /// <summary>
    /// Sends failed recordings again with the current engine. The menu click took the focus away from the
    /// target window, so the text is not inserted but made available for "paste last text".
    /// </summary>
    private async Task RetryFailedAsync()
    {
        if (_retrying || _failed.Count == 0)
        {
            return;
        }

        _retrying = true;
        var token = _cts.Token;
        var pending = _failed.ToArray();
        _failed.Clear();
        var texts = new List<string>();
        try
        {
            for (var i = 0; i < pending.Length; i++)
            {
                if (await TranscribeAndInsertAsync(pending[i], fromOpenMode: false, target: null, insert: false) is { } text)
                {
                    texts.Add(text);
                }
                else if (token.IsCancellationRequested)
                {
                    _failed.AddRange(pending[i..]);
                    break;
                }
            }
        }
        finally
        {
            _retrying = false;
            UpdateState();
        }

        if (texts.Count > 0)
        {
            _lastText = string.Join(" ", texts);
            ShowNotice("Text ist da · " + PasteHint());
        }
    }

    private string PasteHint() =>
        HotkeyDefinition.TryParse(Config.Hotkeys.PasteLast, out var hotkey, out _)
            ? hotkey.ToDisplayString() + " fügt ein"
            : "steht im Verlauf";

    /// <summary>Inserts text that is already remembered. Returns null on success, otherwise what to tell the user.</summary>
    private async Task<string?> TryInsertAsync(string text, IntPtr? target)
    {
        try
        {
            return await TextInserter.InsertAsync(text, Config.Insert, target)
                ? null
                : "Fenster gewechselt · " + PasteHint();
        }
        catch (Exception ex)
        {
            Log.Error("Insert failed", ex);
            return "Einfügen fehlgeschlagen · " + PasteHint();
        }
    }

    private async Task InsertSafeAsync(string text, IntPtr? target)
    {
        if (await TryInsertAsync(text, target) is { } notice)
        {
            ShowNotice(notice);
        }
    }

    /// <summary>Toast in the overlay, or a tray balloon while the overlay shows a running recording.</summary>
    private void ShowNotice(string text)
    {
        if (State is AppState.Idle or AppState.Error)
        {
            _overlay.ShowToast(text, Color.FromArgb(251, 191, 36), durationMs: 4000);
        }
        else
        {
            _tray.ShowBalloonTip(4000, "TalkDrop", text, ToolTipIcon.Info);
        }
    }

    private async Task PreloadNpuAsync()
    {
        if (Config.Engine != EngineIds.Npu || _npuLoading || TranscriberFactory.LoadedNpu is not null || _downloading)
        {
            return;
        }

        if (SafeFind(NpuModelStore.ResolveDirectory(Config.Npu)) is null)
        {
            _tray.ShowBalloonTip(6000, "TalkDrop: NPU-Modell fehlt",
                "TalkDrop öffnen → NPU → „Modell herunterladen“ (einmalig) oder ZIP manuell in den Modellordner legen.", ToolTipIcon.Info);
            return;
        }

        if (!Config.Npu.Preload)
        {
            return;
        }

        _npuLoading = true;
        UpdateState();
        try
        {
            var settings = Config.Npu;
            await Task.Run(() => TranscriberFactory.GetNpu(settings));
        }
        catch (Exception ex)
        {
            ShowError("NPU-Modell konnte nicht geladen werden", ex);
        }
        finally
        {
            _npuLoading = false;
            UpdateState();
        }
    }

    // ================================================================ live preview, lock, updates

    private void PreviewTick()
    {
        if (!_recorder.IsRecording || _openMode || _previewRunning || _transcribing > 0)
        {
            return;
        }

        var npu = TranscriberFactory.LoadedNpu;
        var pcm = _recorder.PeekPcm();
        if (npu is null || pcm.Length < WaveInRecorder.SampleRate * 2)
        {
            return;
        }

        _previewRunning = true;
        var language = Config.Language;
        _ = Task.Run(() =>
            {
                var floats = new float[pcm.Length / 2];
                for (var i = 0; i < floats.Length; i++)
                {
                    floats[i] = (short)(pcm[2 * i] | (pcm[2 * i + 1] << 8)) / 32768f;
                }

                return npu.TryPreview(floats, language);
            })
            .ContinueWith(
                t =>
                {
                    _previewRunning = false;
                    if (t.Status == TaskStatus.RanToCompletion && _recorder.IsRecording && !_openMode && Config.Ui.Overlay)
                    {
                        _overlay.ShowPreview(t.Result);
                    }
                },
                TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void StopPreview()
    {
        _previewTimer.Stop();
        _overlay.ShowPreview(null);
    }

    private void OnSessionSwitch(object? sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        if (e.Reason != Microsoft.Win32.SessionSwitchReason.SessionLock)
        {
            return;
        }

        if (_openMode && Config.OpenMode.StopOnLock)
        {
            Log.Info("Windows locked - stopping open mode");
            StopOpenMode(flush: false);
        }
        else if (_recorder.IsRecording)
        {
            Log.Info("Windows locked - cancelling recording");
            CancelAll();
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        if (!Config.Ui.CheckUpdates)
        {
            return;
        }

        await Task.Delay(TimeSpan.FromSeconds(8));
        await CheckForUpdatesCoreAsync(notifyIfUpToDate: false);
    }

    public async Task CheckForUpdatesManualAsync()
    {
        if (_updateBusy)
        {
            return;
        }

        _updateBusy = true;
        UpdateInfo = "Suche nach Updates …";
        Changed?.Invoke();
        try
        {
            await CheckForUpdatesCoreAsync(notifyIfUpToDate: true);
        }
        finally
        {
            _updateBusy = false;
            Changed?.Invoke();
        }
    }

    private async Task CheckForUpdatesCoreAsync(bool notifyIfUpToDate)
    {
        var update = await UpdateChecker.CheckAsync(MainWindow.AppVersion, CancellationToken.None);
        if (update is { } u)
        {
            _pendingUpdate = u;
            UpdateInfo = $"Version {u.Version} ist verfügbar (du hast {MainWindow.AppVersion}).";
            UpdateUrl = u.Url;
            _updateItem.Text = $"Update auf v{u.Version} installieren …";
            _updateItem.Visible = u.CanInstall;
            _tray.ShowBalloonTip(5000, "TalkDrop-Update", UpdateInfo + " Klick zum Aktualisieren.", ToolTipIcon.Info);
            Changed?.Invoke();
        }
        else if (notifyIfUpToDate)
        {
            _pendingUpdate = null;
            _updateItem.Visible = false;
            UpdateInfo = $"Du nutzt die aktuelle Version ({MainWindow.AppVersion}).";
            Changed?.Invoke();
        }
    }

    public async Task InstallUpdateAsync()
    {
        if (_updateBusy || _pendingUpdate is not { } release)
        {
            return;
        }

        _updateBusy = true;
        _updateItem.Enabled = false;
        var previousInfo = UpdateInfo;
        UpdateInfo = $"Starte Update auf v{release.Version} …";
        Changed?.Invoke();

        try
        {
            if (_openMode)
            {
                StopOpenMode(flush: false);
            }

            if (_recorder.IsRecording)
            {
                CancelAll();
            }

            var progress = new Progress<string>(text =>
            {
                UpdateInfo = text;
                _tray.Text = Truncate("TalkDrop – " + text);
                Changed?.Invoke();
            });

            var staged = await AppUpdater.DownloadAndVerifyAsync(release, progress, CancellationToken.None);
            UpdateInfo = "Installiere Update und starte TalkDrop neu …";
            Changed?.Invoke();

            AppUpdater.ApplyAndRestart(staged);
            ExitThread();
        }
        catch (Exception ex)
        {
            UpdateInfo = previousInfo;
            _updateItem.Enabled = true;
            ShowError("Update fehlgeschlagen", ex);
        }
        finally
        {
            _updateBusy = false;
            Changed?.Invoke();
        }
    }

    // ================================================================ UI state

    private void UpdateState()
    {
        var engine = EngineLabel(Config.Engine);
        var hotkey = DisplayHotkey(Config.Hotkey);
        var mode = Config.Mode == RecordingModes.Toggle ? "drücken" : "halten";
        string overlayText;
        TrayState trayState;

        if (_openMode)
        {
            State = AppState.Listening;
            StatusText = $"Offener Modus aktiv – nach jeder Pause wird eingefügt. Beenden: {DisplayHotkey(Config.Hotkeys.OpenMode)} oder {DisplayHotkey(Config.Hotkeys.Cancel)}.";
            overlayText = _transcribing > 0 ? "Hört zu · transkribiert …" : "Hört zu";
            trayState = TrayState.Listening;
        }
        else if (_recorder.IsRecording)
        {
            State = AppState.Recording;
            StatusText = $"Aufnahme läuft ({engine}).";
            var recBase = Config.Engine == EngineIds.Npu ? "Aufnahme" : $"Aufnahme ({EngineShort(Config.Engine)})";
            overlayText = Config.PostProcess.Style == DictationStyles.Normal ? recBase : $"{recBase} · {DictationStyles.Label(Config.PostProcess.Style)}";
            trayState = TrayState.Recording;
        }
        else if (_npuLoading)
        {
            State = AppState.Loading;
            StatusText = "NPU-Modell wird geladen und aufgewärmt …";
            overlayText = "Lädt NPU-Modell …";
            trayState = TrayState.Transcribing;
        }
        else if (_transcribing > 0 || _rewriting)
        {
            State = AppState.Transcribing;
            var styleLabel = DictationStyles.Label(_transcribing == 0 ? EffectiveRewriteStyle(Config.PostProcess.Style) : Config.PostProcess.Style);
            StatusText = _rewriting ? $"Formuliere als {styleLabel} …" : $"Transkribiert mit {engine} …";
            overlayText = _rewriting ? $"Formuliere als {styleLabel} …" : "Transkribiert …";
            trayState = TrayState.Transcribing;
        }
        else if (DateTime.Now < _errorUntil)
        {
            State = AppState.Error;
            StatusText = _lastError;
            overlayText = string.Empty;
            trayState = TrayState.Error;
        }
        else
        {
            State = AppState.Idle;
            StatusText = $"Engine: {engine} · Diktat: {hotkey} ({mode}) · Offener Modus: {DisplayHotkey(Config.Hotkeys.OpenMode)}";
            overlayText = string.Empty;
            trayState = TrayState.Ready;
        }

        _tray.Icon = TrayIcons.For(trayState);
        _tray.Text = Truncate(State == AppState.Idle ? $"TalkDrop – bereit ({hotkey})" : "TalkDrop – " + (overlayText.Length > 0 ? overlayText : StatusText));
        _statusItem.Text = Config.PostProcess.Style == DictationStyles.Normal
            ? $"{hotkey} ({mode}) · {engine}"
            : $"{hotkey} ({mode}) · {engine} · {DictationStyles.Label(Config.PostProcess.Style)}";
        _dictateItem.Text = _recorder.IsRecording && !_openMode ? "Diktat stoppen" : "Diktat starten";
        _openItem.Checked = _openMode;
        _retryItem.Visible = _failed.Count > 0;
        _retryItem.Text = _failed.Count > 1 ? $"{_failed.Count} Aufnahmen erneut senden" : "Aufnahme erneut senden";
        foreach (ToolStripMenuItem item in _styleMenu.DropDownItems)
        {
            item.Checked = (string?)item.Tag == Config.PostProcess.Style;
        }

        if (Config.Ui.Overlay)
        {
            var cloudWorking = _rewriting || (_transcribing > 0 && Config.Engine != EngineIds.Npu);
            _overlay.ShowState(State, overlayText, () => _recorder.Level, isCloud: cloudWorking);
        }
        else
        {
            _overlay.ShowState(AppState.Idle, string.Empty, null);
        }

        Changed?.Invoke();
    }

    private void ShowError(string title, Exception ex, string? hint = null)
    {
        Log.Error(title, ex);
        _lastError = $"{title}: {ex.Message}";
        _errorUntil = DateTime.Now.AddSeconds(5);
        // Windows cuts balloon texts at 255 characters, so a long API message must not push out the hint.
        var message = hint is not null && ex.Message.Length > 130 ? ex.Message[..130] + " …" : ex.Message;
        _tray.ShowBalloonTip(6000, $"TalkDrop: {title}", hint is null ? message : $"{message}\n{hint}", ToolTipIcon.Error);
        UpdateState();

        var timer = new System.Windows.Forms.Timer { Interval = 5200 };
        timer.Tick += (_, _) =>
        {
            timer.Dispose();
            UpdateState();
        };
        timer.Start();
    }

    private void ShowMainWindow()
    {
        if (_window is null || _window.IsDisposed)
        {
            _window = new MainWindow(this);
            _window.FormClosed += (_, _) => _window = null;
        }

        _window.Show();
        if (_window.WindowState == FormWindowState.Minimized)
        {
            _window.WindowState = FormWindowState.Normal;
        }

        _window.Activate();
    }

    public void SwitchEngine(string id)
    {
        if (!EngineOrder.Contains(id))
        {
            return;
        }

        Config.Engine = id;
        ConfigStore.Save(Config);
        ApplyConfig();
    }

    internal static string EffectiveRewriteStyle(string activeStyle) =>
        activeStyle == DictationStyles.Normal ? DictationStyles.Corrected : activeStyle;

    private async Task RewriteSelectionAsync()
    {
        if (_recorder.IsRecording || _transcribing > 0 || _rewriting)
        {
            return;
        }

        var target = TextInserter.CurrentWindow();
        string? selected;
        try
        {
            selected = await TextInserter.CaptureSelectionAsync();
        }
        catch (Exception ex)
        {
            ShowError("Auswahl konnte nicht gelesen werden", ex);
            return;
        }

        if (string.IsNullOrWhiteSpace(selected))
        {
            _overlay.ShowToast("Kein Text markiert", Color.FromArgb(148, 163, 184), durationMs: 1600);
            return;
        }

        var style = EffectiveRewriteStyle(Config.PostProcess.Style);
        var rewriteSettings = new PostProcessSettings
        {
            Enabled = true,
            Style = style,
            Provider = Config.PostProcess.Provider,
            OpenAiModel = Config.PostProcess.OpenAiModel,
            OpenAiEndpoint = Config.PostProcess.OpenAiEndpoint,
            GeminiModel = Config.PostProcess.GeminiModel,
            ClaudeModel = Config.PostProcess.ClaudeModel,
            ClaudeEndpoint = Config.PostProcess.ClaudeEndpoint,
            CustomPrompt = Config.PostProcess.CustomPrompt,
        };

        _rewriting = true;
        _hotkeys.SetCancelActive(true);
        UpdateState();
        var sw = Stopwatch.StartNew();
        var token = _cts.Token;
        string? notice = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(90));
            var rewritten = await TextRewriter.RewriteAsync(selected, rewriteSettings, Secrets, timeout.Token, Config.Vocabulary);
            if (string.IsNullOrWhiteSpace(rewritten) || timeout.IsCancellationRequested)
            {
                return;
            }

            Log.Info($"Rewrote selection ({selected.Length} -> {rewritten.Length} chars) as {style} in {sw.ElapsedMilliseconds} ms");
            AddHistory(new HistoryEntry(DateTime.Now, rewritten, $"Auswahl · {DictationStyles.Label(style)}", 0, sw.Elapsed.TotalSeconds));
            notice = await TryInsertAsync(rewritten, target);
            MaybeResetStyleToDefault();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Log.Info("Selection rewrite cancelled");
        }
        catch (OperationCanceledException)
        {
            ShowError("Zeitüberschreitung", new TimeoutException("Keine Antwort innerhalb von 90 s. Dein Text ist unverändert."));
        }
        catch (Exception ex)
        {
            ShowError("Auswahl konnte nicht umformuliert werden", ex);
        }
        finally
        {
            _rewriting = false;
            _hotkeys.SetCancelActive(_recorder.IsRecording || _transcribing > 0);
            UpdateState();
            if (notice is not null)
            {
                ShowNotice(notice);
            }
        }
    }

    internal static bool TryResetStyleToDefault(PostProcessSettings settings)
    {
        if (!settings.ResetToDefaultAfterUse)
        {
            return false;
        }

        var target = DictationStyles.All.Contains(settings.DefaultStyle)
            ? settings.DefaultStyle
            : DictationStyles.Corrected;
        if (settings.Style == target)
        {
            return false;
        }

        settings.Style = target;
        return true;
    }

    private void MaybeResetStyleToDefault()
    {
        if (TryResetStyleToDefault(Config.PostProcess))
        {
            ConfigStore.Save(Config);
            Log.Info($"Auto-reset style back to '{Config.PostProcess.Style}'");
            UpdateState();
        }
    }

    public void SwitchStyle(string style)
    {
        if (!DictationStyles.All.Contains(style))
        {
            return;
        }

        Config.PostProcess.Style = style;
        ConfigStore.Save(Config);
        UpdateState();

        var idx = Array.IndexOf(DictationStyles.All, style);
        var accent = style == DictationStyles.Normal
            ? Color.FromArgb(34, 197, 94)
            : Color.FromArgb(129, 140, 248);
        _overlay.ShowToast($"Stil: {DictationStyles.Label(style)}", accent, idx, DictationStyles.All.Length);
    }

    private void AddHistory(HistoryEntry entry)
    {
        _lastText = entry.Text;
        if (Config.Ui.HistorySize <= 0)
        {
            return;
        }

        _history.Insert(0, entry);
        TrimHistory();
    }

    private void TrimHistory()
    {
        var max = Math.Max(0, Config.Ui.HistorySize);
        if (_history.Count > max)
        {
            _history.RemoveRange(max, _history.Count - max);
        }
    }

    private void RebuildHistoryMenu()
    {
        _historyMenu.DropDownItems.Clear();
        if (_history.Count == 0)
        {
            _historyMenu.DropDownItems.Add(new ToolStripMenuItem("(leer)") { Enabled = false });
            return;
        }

        foreach (var entry in _history.Take(10))
        {
            var text = entry.Text.Length > 60 ? entry.Text[..60] + " …" : entry.Text;
            var item = new ToolStripMenuItem($"{entry.Time:HH:mm}  {text}") { ToolTipText = "Klicken = in Zwischenablage kopieren" };
            item.Click += (_, _) => Clipboard.SetText(entry.Text);
            _historyMenu.DropDownItems.Add(item);
        }
    }

    private void Beep(bool start)
    {
        if (Config.Ui.Sounds)
        {
            (start ? SystemSounds.Asterisk : SystemSounds.Beep).Play();
        }
    }

    private static NpuModelStore.ModelFiles? SafeFind(string dir)
    {
        try
        {
            return NpuModelStore.Find(dir);
        }
        catch (Exception ex)
        {
            Log.Warn($"Model lookup failed: {ex.Message}");
            return null;
        }
    }

    private static string DisplayHotkey(string combo) =>
        HotkeyDefinition.TryParse(combo, out var hk, out _) ? hk.ToDisplayString() : "–";

    private static string Truncate(string text) => text.Length > 63 ? text[..63] : text;

    internal static string EngineLabel(string id) => id switch
    {
        EngineIds.Npu => "NPU (lokal)",
        EngineIds.OpenAi => "OpenAI (Cloud)",
        EngineIds.Gemini => "Gemini (Cloud)",
        _ => id,
    };

    private static string EngineShort(string id) => id switch
    {
        EngineIds.Npu => "NPU",
        EngineIds.OpenAi => "OpenAI",
        EngineIds.Gemini => "Gemini",
        _ => id,
    };

    protected override void ExitThreadCore()
    {
        Log.Info("Exiting");
        _maxTimer.Stop();
        _openTimer.Stop();
        _previewTimer.Stop();
        Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
        _vad?.Dispose();
        _hotkeys.Dispose();
        _recorder.Dispose();
        _overlay.Dispose();
        _window?.Close();
        TranscriberFactory.ReleaseNpu();
        _tray.Visible = false;
        _tray.Dispose();
        base.ExitThreadCore();
    }
}
