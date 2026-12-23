using TalkDrop.Core.Config;
using TalkDrop.Core.Security;

namespace TalkDrop.App.Ui;

/// <summary>
/// Renders each page of the real main window (with demo data) and the overlay to PNG files.
/// Invoked as: TalkDrop.exe --screenshots &lt;output-dir&gt; [theme] [simulated scaling, e.g. 1.5]
/// </summary>
internal static class ScreenshotRenderer
{
    public static int Render(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        var demo = new DemoController();

        using (var window = new MainWindow(demo))
        {
            window.StartPosition = FormStartPosition.Manual;
            window.Location = new Point(0, 0);
            window.Show();

            foreach (var page in new[] { "home", "hotkeys", "engines", "styles", "npu", "open", "file", "general", "history" })
            {
                window.Navigate(page);
                Pump();
                Save(window, Path.Combine(outputDir, $"{page}.png"));
            }

            window.Close();
        }

        using (var overlay = new RecordingOverlay())
        {
            demo.Level = 0.05f;
            overlay.ShowState(AppState.Listening, "Hört zu", () => demo.Level);
            for (var i = 0; i < 24; i++)
            {
                demo.Level = (float)(0.02 + 0.06 * Math.Abs(Math.Sin(i / 2.5)));
                overlay.Invoke(() => { });
                Thread.Sleep(90);
                Pump();
            }

            Save(overlay, Path.Combine(outputDir, "overlay.png"));
        }

        return 0;
    }

    private static void Pump()
    {
        for (var i = 0; i < 10; i++)
        {
            Application.DoEvents();
            Thread.Sleep(30);
        }
    }

    private static void Save(Control control, string path)
    {
        using var bitmap = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(bitmap, new Rectangle(Point.Empty, control.Size));
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    private sealed class DemoController : IAppController
    {
        private readonly List<HistoryEntry> _history =
        [
            new(DateTime.Today.AddHours(9).AddMinutes(41), "Der StoreFront-Server antwortet wieder, der VDA hat sich nach dem Neustart korrekt registriert.", "NPU", 6.2, 0.9),
            new(DateTime.Today.AddHours(9).AddMinutes(37), "Bitte prüfe die FSLogix-Profile auf dem zweiten Session Host.", "NPU", 3.8, 0.6),
            new(DateTime.Today.AddHours(9).AddMinutes(30), "Ticket aktualisiert: NetScaler-Zertifikat erneuert, Monitoring wieder grün.", "NPU", 5.1, 0.8),
            new(DateTime.Today.AddHours(9).AddMinutes(12), "Kurze Rückmeldung an das Team: Wartungsfenster heute ab 18 Uhr.", "OpenAI", 4.0, 1.4),
        ];

        public float Level { get; set; }

        public AppConfig Config { get; } = new();

        public SecretStore Secrets { get; } = new(Path.Combine(Path.GetTempPath(), "talkdrop-demo-secrets.json"));

        public AppState State => AppState.Idle;

        public string StatusText => "Engine: NPU (lokal) · Diktat: Strg + Alt + Leertaste (halten) · Offener Modus: Strg + Alt + L";

        public bool OpenModeActive => false;

        public IReadOnlyList<HistoryEntry> History => _history;

        public IReadOnlyList<string> HotkeyErrors => [];

        public int FailedCount => 0;

        public bool FileBusy => false;

        public string FileStatus => string.Empty;

        public string FileText => string.Empty;

        public string? UpdateInfo => null;

        public string? UpdateUrl => null;

        public bool UpdateAvailable => false;

        public bool UpdateBusy => false;

        public string NpuStatus => "Modell: whisper_small (Snapdragon X2 Elite)\nStatus: geladen, Zero-Copy aktiv\nOrdner: %LOCALAPPDATA%\\TalkDrop\\models\\npu";

        public event Action? Changed
        {
            add { }
            remove { }
        }

        public void ToggleDictation()
        {
        }

        public void ToggleOpenMode()
        {
        }

        public void SwitchStyle(string style)
        {
        }

        public void SwitchEngine(string engineId)
        {
        }

        public void PreviewOverlay(string themeMode)
        {
        }

        public void ReplaceConfig(AppConfig config)
        {
        }

        public void ApplyConfig()
        {
        }

        public Task DownloadNpuModelAsync() => Task.CompletedTask;

        public Task CheckForUpdatesManualAsync() => Task.CompletedTask;

        public Task InstallUpdateAsync() => Task.CompletedTask;

        public Task RetryFailedAsync() => Task.CompletedTask;

        public void DiscardFailed()
        {
        }

        public Task TranscribeFileAsync(string path) => Task.CompletedTask;

        public void CancelFile()
        {
        }

        public void SuspendHotkeys(bool suspend)
        {
        }

        public void ClearHistory()
        {
        }

        public void OpenFolder(string path)
        {
        }
    }
}
