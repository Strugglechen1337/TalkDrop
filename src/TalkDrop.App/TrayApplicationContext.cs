using System.Diagnostics;
using TalkDrop.App.Hotkeys;
using TalkDrop.Core;
using TalkDrop.Core.Abstractions;
using TalkDrop.Core.Audio;
using TalkDrop.Core.Config;
using TalkDrop.Core.Security;
using TalkDrop.Engines;

namespace TalkDrop.App;

/// <summary>
/// Tray shell and pipeline: hotkey → recorder → engine → inserter.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private static readonly TimeSpan MinDuration = TimeSpan.FromMilliseconds(400);

    private readonly NotifyIcon _tray;
    private readonly HotkeyManager _hotkeys = new();
    private readonly WaveInRecorder _recorder = new();
    private readonly SecretStore _secrets = new(AppPaths.SecretsFile);
    private readonly System.Windows.Forms.Timer _maxTimer = new();
    private readonly ToolStripMenuItem _statusItem = new() { Enabled = false };
    private readonly ToolStripMenuItem _engineMenu = new("Engine");
    private readonly ToolStripMenuItem _autostartItem = new("Mit Windows starten") { CheckOnClick = true };

    private AppConfig _config;
    private bool _busy;
    private SettingsForm? _settings;

    public TrayApplicationContext()
    {
        Log.Cleanup();
        _config = ConfigStore.Load();

        foreach (var id in new[] { EngineIds.OpenAi, EngineIds.Gemini, EngineIds.Local })
        {
            var item = new ToolStripMenuItem(EngineLabel(id)) { Tag = id };
            item.Click += (_, _) => SwitchEngine(id);
            _engineMenu.DropDownItems.Add(item);
        }

        _autostartItem.Checked = Autostart.IsEnabled;
        _autostartItem.CheckedChanged += (_, _) => ToggleAutostart();

        var menu = new ContextMenuStrip();
        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_engineMenu);
        menu.Items.Add("Einstellungen …", null, (_, _) => ShowSettings());
        menu.Items.Add(_autostartItem);
        menu.Items.Add("Ordner öffnen", null, (_, _) => OpenFolder());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Beenden", null, (_, _) => ExitThread());

        _tray = new NotifyIcon
        {
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.DoubleClick += (_, _) => ShowSettings();

        _hotkeys.Pressed += OnHotkeyPressed;
        _hotkeys.Released += OnHotkeyReleased;

        _maxTimer.Tick += (_, _) =>
        {
            Log.Warn("Max recording length reached");
            StopAndTranscribe();
        };

        ApplyConfig();
        SetState(TrayState.Ready);
        Log.Info($"Started. BaseDir={AppPaths.BaseDir} Portable={AppPaths.IsPortable} Arch={System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");

        if (_config.Engine is EngineIds.OpenAi or EngineIds.Gemini && !_secrets.Has(_config.Engine))
        {
            _tray.ShowBalloonTip(5000, "TalkDrop", "Noch kein API-Key hinterlegt. Doppelklick auf das Tray-Icon öffnet die Einstellungen.", ToolTipIcon.Info);
        }
    }

    // ---- pipeline ----

    private void OnHotkeyPressed()
    {
        if (_config.Mode == RecordingModes.Toggle && _recorder.IsRecording)
        {
            StopAndTranscribe();
        }
        else
        {
            StartRecording();
        }
    }

    private void OnHotkeyReleased()
    {
        if (_config.Mode == RecordingModes.PushToTalk && _recorder.IsRecording)
        {
            StopAndTranscribe();
        }
    }

    private void StartRecording()
    {
        if (_busy || _recorder.IsRecording)
        {
            return;
        }

        try
        {
            _recorder.Start();
            _maxTimer.Interval = Math.Max(5, _config.MaxRecordingSeconds) * 1000;
            _maxTimer.Start();
            SetState(TrayState.Recording);
        }
        catch (Exception ex)
        {
            ShowError("Aufnahme fehlgeschlagen", ex);
        }
    }

    private async void StopAndTranscribe()
    {
        if (!_recorder.IsRecording)
        {
            return;
        }

        _maxTimer.Stop();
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

        if (recording.Duration < MinDuration)
        {
            SetState(TrayState.Ready);
            return;
        }

        if (_config.KeepAudio)
        {
            File.WriteAllBytes(Path.Combine(AppPaths.BaseDir, "last.wav"), recording.Wav);
        }

        _busy = true;
        SetState(TrayState.Transcribing);
        try
        {
            var engine = TranscriberFactory.Create(_config, _secrets);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            var result = await engine.TranscribeAsync(
                new TranscriptionRequest(recording.Wav, _config.Language, _config.Vocabulary),
                cts.Token);

            var text = result.Text.Trim();
            Log.Info($"Transcribed {recording.Duration.TotalSeconds:F1}s audio via {result.EngineId} in {result.Duration.TotalMilliseconds:F0} ms, {text.Length} chars");

            if (text.Length > 0)
            {
                await TextInserter.InsertAsync(text);
            }

            SetState(TrayState.Ready);
        }
        catch (OperationCanceledException)
        {
            ShowError("Zeitüberschreitung", new TimeoutException("Die Engine hat nicht innerhalb von 90 s geantwortet."));
        }
        catch (Exception ex)
        {
            ShowError("Transkription fehlgeschlagen", ex);
        }
        finally
        {
            _busy = false;
        }
    }

    // ---- config / UI ----

    private void ApplyConfig()
    {
        foreach (ToolStripMenuItem item in _engineMenu.DropDownItems)
        {
            item.Checked = (string?)item.Tag == _config.Engine;
        }

        if (!HotkeyDefinition.TryParse(_config.Hotkey, out var hotkey, out var error))
        {
            ShowError("Hotkey ungültig", new FormatException($"{_config.Hotkey}: {error}"));
            return;
        }

        try
        {
            _hotkeys.Apply(hotkey, _config.Mode != RecordingModes.Toggle);
        }
        catch (Exception ex)
        {
            ShowError("Hotkey konnte nicht registriert werden", ex);
        }

        UpdateStatusText();
    }

    private void SwitchEngine(string id)
    {
        _config.Engine = id;
        ConfigStore.Save(_config);
        ApplyConfig();
    }

    private void ShowSettings()
    {
        if (_settings is { IsDisposed: false })
        {
            _settings.Activate();
            return;
        }

        _settings = new SettingsForm(_config, _secrets);
        _settings.FormClosed += (_, _) =>
        {
            if (_settings?.DialogResult == DialogResult.OK)
            {
                ApplyConfig();
            }

            _settings = null;
        };
        _settings.Show();
    }

    private void ToggleAutostart()
    {
        try
        {
            Autostart.Set(_autostartItem.Checked);
        }
        catch (Exception ex)
        {
            ShowError("Autostart konnte nicht gesetzt werden", ex);
        }
    }

    private static void OpenFolder()
    {
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.BaseDir}\"") { UseShellExecute = true });
    }

    private void SetState(TrayState state)
    {
        _tray.Icon = TrayIcons.For(state);
        var text = state switch
        {
            TrayState.Recording => "TalkDrop – nimmt auf …",
            TrayState.Transcribing => "TalkDrop – transkribiert …",
            TrayState.Error => "TalkDrop – Fehler (siehe Log)",
            _ => $"TalkDrop – bereit ({_config.Hotkey}, {EngineLabel(_config.Engine)})",
        };
        _tray.Text = text.Length > 63 ? text[..63] : text; // NotifyIcon limit
    }

    private void UpdateStatusText()
    {
        var mode = _config.Mode == RecordingModes.Toggle ? "Toggle" : "Halten";
        _statusItem.Text = $"{_config.Hotkey} ({mode}) · {EngineLabel(_config.Engine)}";
        if (!_recorder.IsRecording && !_busy)
        {
            SetState(TrayState.Ready);
        }
    }

    private void ShowError(string title, Exception ex)
    {
        Log.Error(title, ex);
        SetState(TrayState.Error);
        _tray.ShowBalloonTip(6000, $"TalkDrop: {title}", ex.Message, ToolTipIcon.Error);

        var timer = new System.Windows.Forms.Timer { Interval = 4000 };
        timer.Tick += (_, _) =>
        {
            timer.Dispose();
            if (!_recorder.IsRecording && !_busy)
            {
                SetState(TrayState.Ready);
            }
        };
        timer.Start();
    }

    private static string EngineLabel(string id) => id switch
    {
        EngineIds.OpenAi => "OpenAI (Cloud)",
        EngineIds.Gemini => "Gemini (Cloud)",
        EngineIds.Local => "Lokal (Phase 2)",
        EngineIds.Npu => "NPU (Phase 3)",
        _ => id,
    };

    protected override void ExitThreadCore()
    {
        Log.Info("Exiting");
        _maxTimer.Stop();
        _hotkeys.Dispose();
        _recorder.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        base.ExitThreadCore();
    }
}
