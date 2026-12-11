using System.Diagnostics;
using System.Reflection;
using TalkDrop.App.Hotkeys;
using TalkDrop.Core;
using TalkDrop.Core.Config;
using TalkDrop.Engines;
using TalkDrop.Engines.Npu;

namespace TalkDrop.App.Ui;

/// <summary>
/// Main window: sidebar navigation, live status, hotkey editor, engines with API keys,
/// NPU model management, hands-free mode, history and info.
/// </summary>
internal sealed class MainWindow : Form
{
    private const int CardWidth = 660;

    private readonly IAppController _app;
    private readonly Panel _content = new() { Dock = DockStyle.Fill, BackColor = Theme.Background, AutoScroll = true, Padding = new Padding(32, 24, 32, 24) };
    private readonly Panel _saveBar = new() { Dock = DockStyle.Bottom, Height = 60, BackColor = Color.White, Padding = new Padding(32, 12, 32, 12) };
    private readonly Label _saveStatus = Theme.MakeLabel(string.Empty, Theme.Small, Theme.Muted);
    private readonly List<(NavButton Button, string Key)> _nav = new();
    private readonly Dictionary<string, Func<Control>> _pages = new();
    private readonly HashSet<string> _settingsPages = ["hotkeys", "engines", "npu", "open", "general"];
    private string _current = "home";

    // editors (bound to config)
    private readonly HotkeyBox _hkDictate = new();
    private readonly HotkeyBox _hkOpen = new();
    private readonly HotkeyBox _hkCancel = new(allowNoModifier: true);
    private readonly HotkeyBox _hkPaste = new();
    private readonly HotkeyBox _hkCycle = new();
    private readonly HotkeyBox _hkShow = new();
    private readonly RadioButton _modePtt = new() { Text = "Halten zum Sprechen (Push-to-Talk)", AutoSize = true, Font = Theme.Body };
    private readonly RadioButton _modeToggle = new() { Text = "Einmal drücken = Start, nochmal = Stopp", AutoSize = true, Font = Theme.Body };

    private readonly RadioButton _engNpu = new() { Text = "NPU – lokal auf dem Snapdragon (empfohlen, Audio bleibt auf dem Gerät)", AutoSize = true, Font = Theme.BodyBold };
    private readonly RadioButton _engOpenAi = new() { Text = "OpenAI – Cloud", AutoSize = true, Font = Theme.BodyBold };
    private readonly RadioButton _engGemini = new() { Text = "Google Gemini – Cloud", AutoSize = true, Font = Theme.BodyBold };
    private readonly TextBox _language = Theme.MakeTextBox(80);
    private readonly TextBox _openAiModel = Theme.MakeTextBox(240);
    private readonly TextBox _openAiKey = Theme.MakeTextBox(330, password: true);
    private readonly Label _openAiTest = Theme.MakeLabel(string.Empty, Theme.Small, Theme.Muted);
    private readonly TextBox _geminiModel = Theme.MakeTextBox(240);
    private readonly TextBox _geminiKey = Theme.MakeTextBox(330, password: true);
    private readonly Label _geminiTest = Theme.MakeLabel(string.Empty, Theme.Small, Theme.Muted);
    private readonly TextBox _vocabulary = new() { Multiline = true, Width = 600, Height = 96, ScrollBars = ScrollBars.Vertical, Font = Theme.Body, BorderStyle = BorderStyle.FixedSingle, AcceptsReturn = true };

    private readonly ComboBox _npuPerf = Theme.Combo("burst", "sustained_high_performance", "high_performance", "balanced", "power_saver");
    private readonly CheckBox _npuPreload = Theme.Check("Modell beim Start laden (erstes Diktat ohne Wartezeit)");
    private readonly CheckBox _npuPrompt = Theme.Check("Vokabelliste als Whisper-Prompt nutzen (bessere Schreibweise von Fachbegriffen)");
    private readonly CheckBox _npuShared = Theme.Check("Zero-Copy-Speicher zwischen CPU und NPU (schneller, fällt automatisch zurück)");
    private readonly Label _npuStatus = Theme.MakeLabel(string.Empty, Theme.Body, Theme.Text, CardWidth - 60);
    private readonly Label _npuProgress = Theme.MakeLabel(string.Empty, Theme.Small, Theme.Muted);

    private readonly NumericUpDown _openSilence = Theme.Number(300, 5000, 100);
    private readonly NumericUpDown _openMinSpeech = Theme.Number(100, 3000, 50);
    private readonly NumericUpDown _openMaxSeg = Theme.Number(5, 29, 1);
    private readonly NumericUpDown _openAutoStop = Theme.Number(0, 240, 1);
    private readonly NumericUpDown _silenceThreshold = Theme.Number(0.001m, 0.05m, 0.001m, 3);
    private readonly CheckBox _openSpace = Theme.Check("Leerzeichen zwischen aufeinanderfolgenden Sätzen einfügen");

    private readonly CheckBox _overlay = Theme.Check("Status-Anzeige unten am Bildschirm während Aufnahme/Transkription");
    private readonly CheckBox _sounds = Theme.Check("Kurze Töne bei Start/Stopp");
    private readonly CheckBox _autostart = Theme.Check("Mit Windows starten (nur für diesen Benutzer, ohne Admin)");
    private readonly NumericUpDown _historySize = Theme.Number(0, 200, 5);

    // live controls on the home page
    private readonly StatusDot _homeDot = new();
    private readonly Label _homeState = Theme.MakeLabel(string.Empty, Theme.Big);
    private readonly Label _homeDetail = Theme.MakeLabel(string.Empty, Theme.Body, Theme.Muted, CardWidth - 60);
    private readonly Button _homeDictate;
    private readonly Button _homeOpen;
    private readonly FlowLayoutPanel _homeHistory = new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Theme.Card };
    private readonly ListView _historyList = new() { View = View.Details, FullRowSelect = true, Width = CardWidth - 44, Height = 380, Font = Theme.Body, BorderStyle = BorderStyle.None, HeaderStyle = ColumnHeaderStyle.Nonclickable };

    public MainWindow(IAppController app)
    {
        _app = app;
        Text = "TalkDrop";
        Icon = AppIcon.Window;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(940, 720);
        MinimumSize = new Size(900, 600);
        BackColor = Theme.Background;
        Font = Theme.Body;
        AutoScaleMode = AutoScaleMode.Dpi;
        KeyPreview = true;

        _homeDictate = Theme.Primary("🎙  Diktat starten", (_, _) => _app.ToggleDictation());
        _homeOpen = Theme.Secondary("👂  Offener Modus", (_, _) => _app.ToggleOpenMode());

        foreach (var box in new[] { _hkDictate, _hkOpen, _hkCancel, _hkPaste, _hkCycle, _hkShow })
        {
            box.CaptureStateChanged += capturing => _app.SuspendHotkeys(capturing);
        }

        BuildChrome();
        RegisterPages();
        LoadValues();
        Navigate("home");

        _app.Changed += OnAppChanged;
        FormClosed += (_, _) => _app.Changed -= OnAppChanged;
    }

    public void Navigate(string key)
    {
        if (!_pages.TryGetValue(key, out var factory))
        {
            return;
        }

        _current = key;
        foreach (var (button, k) in _nav)
        {
            button.Selected = k == key;
        }

        _content.SuspendLayout();
        _content.Controls.Clear();
        var page = factory();
        page.Location = new Point(_content.Padding.Left, _content.Padding.Top);
        _content.Controls.Add(page);
        _content.ResumeLayout();
        _content.AutoScrollPosition = Point.Empty;
        _saveBar.Visible = _settingsPages.Contains(key);
        RefreshLive();
    }

    // ---------------------------------------------------------------- chrome

    private void BuildChrome()
    {
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 230, BackColor = Theme.Sidebar };
        var brand = new Panel { Dock = DockStyle.Top, Height = 92, BackColor = Theme.Sidebar };
        brand.Paint += (_, e) =>
        {
            Theme.DrawLogo(e.Graphics, new RectangleF(22, 24, 40, 46), Color.FromArgb(96, 165, 250), Theme.Violet, Color.White);
            using var title = new Font("Segoe UI Semibold", 15f);
            using var sub = new Font("Segoe UI", 8.5f);
            e.Graphics.DrawString("TalkDrop", title, Brushes.White, 70, 26);
            using var muted = new SolidBrush(Theme.SidebarText);
            e.Graphics.DrawString("Sprechen. Loslassen. Fertig.", sub, muted, 72, 54);
        };

        var items = new (string Key, string Icon, string Text)[]
        {
            ("home", "🏠", "Übersicht"),
            ("hotkeys", "⌨", "Hotkeys"),
            ("engines", "☁", "Engines & API-Keys"),
            ("npu", "⚡", "NPU (Snapdragon)"),
            ("open", "👂", "Offener Modus"),
            ("general", "⚙", "Allgemein"),
            ("history", "🕘", "Verlauf"),
            ("info", "ℹ", "Info"),
        };

        // Dock=Top stacks in reverse order of adding.
        foreach (var (key, icon, text) in Enumerable.Reverse(items))
        {
            var button = new NavButton(icon, text);
            button.Click += (_, _) => Navigate(key);
            sidebar.Controls.Add(button);
            _nav.Add((button, key));
        }

        sidebar.Controls.Add(brand);

        var version = Theme.MakeLabel("v" + AppVersion, Theme.Small, Theme.SidebarText);
        version.Dock = DockStyle.Bottom;
        version.Padding = new Padding(22, 0, 0, 14);
        sidebar.Controls.Add(version);

        var save = Theme.Primary("Speichern", (_, _) => Save());
        var revert = Theme.Secondary("Verwerfen", (_, _) =>
        {
            LoadValues();
            Navigate(_current);
            _saveStatus.Text = "Änderungen verworfen.";
        });
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.White };
        buttons.Controls.Add(revert);
        buttons.Controls.Add(save);
        _saveStatus.Dock = DockStyle.Fill;
        _saveStatus.AutoSize = false;
        _saveStatus.TextAlign = ContentAlignment.MiddleLeft;
        _saveBar.Controls.Add(_saveStatus);
        _saveBar.Controls.Add(buttons);
        _saveBar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, 0, _saveBar.Width, 0);
        };

        Controls.Add(_content);
        Controls.Add(_saveBar);
        Controls.Add(sidebar);
    }

    private static FlowLayoutPanel PageRoot(string title, string subtitle)
    {
        var root = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Background,
        };
        root.Controls.Add(Theme.MakeLabel(title, Theme.Title));
        var sub = Theme.MakeLabel(subtitle, Theme.Body, Theme.Muted, CardWidth);
        sub.Margin = new Padding(0, 0, 0, 18);
        root.Controls.Add(sub);
        return root;
    }

    private void RegisterPages()
    {
        _pages["home"] = BuildHome;
        _pages["hotkeys"] = BuildHotkeys;
        _pages["engines"] = BuildEngines;
        _pages["npu"] = BuildNpu;
        _pages["open"] = BuildOpenMode;
        _pages["general"] = BuildGeneral;
        _pages["history"] = BuildHistory;
        _pages["info"] = BuildInfo;
    }

    // ---------------------------------------------------------------- pages

    private Control BuildHome()
    {
        var root = PageRoot("Übersicht", "Alles läuft im Hintergrund. Diktieren geht in jedem Programm per Hotkey.");

        var status = new Card(width: CardWidth);
        var line = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Card };
        line.Controls.Add(_homeDot);
        line.Controls.Add(_homeState);
        status.Add(line);
        status.Add(_homeDetail);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Card, Margin = new Padding(0, 10, 0, 0) };
        actions.Controls.Add(_homeDictate);
        actions.Controls.Add(_homeOpen);
        status.Add(actions);
        root.Controls.Add(status);

        var keys = new Card("Hotkeys", "Funktionieren global in jeder Anwendung.", CardWidth);
        AddHotkeyLine(keys, "Diktat", _app.Config.Hotkey, _app.Config.Mode == RecordingModes.Toggle ? "drücken = Start/Stopp" : "halten, sprechen, loslassen");
        AddHotkeyLine(keys, "Offener Modus", _app.Config.Hotkeys.OpenMode, "einmal drücken, TalkDrop hört dauerhaft zu");
        AddHotkeyLine(keys, "Abbrechen", _app.Config.Hotkeys.Cancel, "verwirft die laufende Aufnahme");
        AddHotkeyLine(keys, "Letzten Text einfügen", _app.Config.Hotkeys.PasteLast, string.Empty);
        AddHotkeyLine(keys, "Engine wechseln", _app.Config.Hotkeys.CycleEngine, "NPU → OpenAI → Gemini");
        AddHotkeyLine(keys, "Fenster öffnen", _app.Config.Hotkeys.ShowWindow, string.Empty);
        var change = Theme.Secondary("Hotkeys ändern", (_, _) => Navigate("hotkeys"));
        keys.Add(change);
        root.Controls.Add(keys);

        var recent = new Card("Zuletzt diktiert", "Nur im Arbeitsspeicher – wird nie auf die Festplatte geschrieben.", CardWidth);
        recent.Add(_homeHistory);
        root.Controls.Add(recent);
        return root;
    }

    private static void AddHotkeyLine(Card card, string caption, string combo, string hint)
    {
        var text = HotkeyDefinition.TryParse(combo, out var hk, out _) ? hk.ToDisplayString() : "– aus –";
        var chip = Theme.MakeLabel(text, Theme.BodyBold, Theme.Accent);
        chip.AutoSize = false;
        chip.Size = new Size(220, 28);
        chip.TextAlign = ContentAlignment.MiddleLeft;
        var hintLabel = Theme.MakeLabel(hint, Theme.Small, Theme.Muted);
        hintLabel.Margin = new Padding(0, 9, 0, 0);
        card.Row(caption, chip, hintLabel);
    }

    private Control BuildHotkeys()
    {
        var root = PageRoot("Hotkeys", "In ein Feld klicken und die gewünschte Kombination drücken. Rücktaste/Entf = deaktivieren.");

        var dictate = new Card("Diktat", "Der wichtigste Hotkey. Der Text wird dort eingefügt, wo der Cursor steht.", CardWidth);
        dictate.Row("Tastenkombination", _hkDictate);
        dictate.Add(_modePtt);
        dictate.Add(_modeToggle);
        root.Controls.Add(dictate);

        var more = new Card("Weitere Aktionen", null, CardWidth);
        more.Row("Offener Modus", _hkOpen, Hint("an/aus – hört dauerhaft zu"));
        more.Row("Abbrechen", _hkCancel, Hint("nur während Aufnahme aktiv"));
        more.Row("Letzten Text einfügen", _hkPaste);
        more.Row("Engine wechseln", _hkCycle);
        more.Row("Fenster öffnen", _hkShow);
        more.Add(Theme.Secondary("Standardwerte", (_, _) =>
        {
            var defaults = new AppConfig();
            _hkDictate.Value = defaults.Hotkey;
            _hkOpen.Value = defaults.Hotkeys.OpenMode;
            _hkCancel.Value = defaults.Hotkeys.Cancel;
            _hkPaste.Value = defaults.Hotkeys.PasteLast;
            _hkCycle.Value = defaults.Hotkeys.CycleEngine;
            _hkShow.Value = defaults.Hotkeys.ShowWindow;
            _modePtt.Checked = true;
        }));
        root.Controls.Add(more);

        if (_app.HotkeyErrors.Count > 0)
        {
            var errors = new Card("Konflikte", null, CardWidth);
            foreach (var error in _app.HotkeyErrors)
            {
                errors.Add(Theme.MakeLabel("⚠ " + error, Theme.Body, Theme.Danger, CardWidth - 60));
            }

            root.Controls.Add(errors);
        }

        return root;
    }

    private Control BuildEngines()
    {
        var root = PageRoot("Engines & API-Keys", "Wähle, wo gesprochen in Text umgewandelt wird. Keys werden mit Windows-DPAPI verschlüsselt gespeichert.");

        var choose = new Card("Aktive Engine", "Wechsel jederzeit auch per Hotkey oder Tray-Menü.", CardWidth);
        choose.Add(_engNpu);
        choose.Add(_engOpenAi);
        choose.Add(_engGemini);
        choose.Row("Sprache", _language, Hint("ISO-Code, z. B. de, en, fr"));
        root.Controls.Add(choose);

        var openAi = new Card("OpenAI", "Endpoint /v1/audio/transcriptions. Key unter platform.openai.com.", CardWidth);
        openAi.Row("Modell", _openAiModel);
        openAi.Row("API-Key", _openAiKey, Theme.Secondary("Testen", async (_, _) => await TestKeyAsync(EngineIds.OpenAi, _openAiKey, _openAiTest)));
        openAi.Add(_openAiTest);
        root.Controls.Add(openAi);

        var gemini = new Card("Google Gemini", "generateContent mit Audio. Key unter aistudio.google.com.", CardWidth);
        gemini.Row("Modell", _geminiModel);
        gemini.Row("API-Key", _geminiKey, Theme.Secondary("Testen", async (_, _) => await TestKeyAsync(EngineIds.Gemini, _geminiKey, _geminiTest)));
        gemini.Add(_geminiTest);
        root.Controls.Add(gemini);

        var vocab = new Card("Vokabular", "Ein Begriff pro Zeile. Hilft allen Engines bei der Schreibweise von Fachbegriffen.", CardWidth);
        vocab.Add(_vocabulary);
        root.Controls.Add(vocab);
        return root;
    }

    private Control BuildNpu()
    {
        var root = PageRoot("NPU (Snapdragon)", "Whisper läuft lokal auf der Hexagon-NPU. Keine Cloud, kein Datenabfluss.");

        var status = new Card("Status", null, CardWidth);
        status.Add(_npuStatus);
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Card };
        buttons.Controls.Add(Theme.Primary("Modell herunterladen", async (_, _) => await DownloadAsync()));
        buttons.Controls.Add(Theme.Secondary("Modellordner öffnen", (_, _) =>
        {
            var dir = NpuModelStore.ResolveDirectory(_app.Config.Npu);
            Directory.CreateDirectory(dir);
            _app.OpenFolder(dir);
        }));
        status.Add(buttons);
        status.Add(_npuProgress);
        status.Add(Theme.MakeLabel("Kein Internetzugriff auf Qualcomm? ZIP im Browser laden und in den Modellordner legen – TalkDrop entpackt es beim nächsten Start.", Theme.Small, Theme.Muted, CardWidth - 60));
        root.Controls.Add(status);

        var perf = new Card("Leistung", null, CardWidth);
        perf.Row("Performance-Modus", _npuPerf);
        perf.Add(_npuPreload);
        perf.Add(_npuShared);
        perf.Add(_npuPrompt);
        root.Controls.Add(perf);
        return root;
    }

    private Control BuildOpenMode()
    {
        var root = PageRoot("Offener Modus", "Einmal per Hotkey starten – TalkDrop hört zu und fügt nach jeder Sprechpause den Text ein. Nochmal drücken oder Esc beendet.");

        var card = new Card("Pausen-Erkennung", null, CardWidth);
        card.Row("Pause bis Einfügen", _openSilence, Hint("ms"));
        card.Row("Mindest-Sprechdauer", _openMinSpeech, Hint("ms – kürzere Geräusche werden ignoriert"));
        card.Row("Max. Satzlänge", _openMaxSeg, Hint("Sekunden"));
        card.Row("Automatisch beenden", _openAutoStop, Hint("Minuten ohne Sprache (0 = nie)"));
        card.Row("Stille-Schwelle", _silenceThreshold, Hint("RMS 0,001–0,05 – höher bei lauter Umgebung"));
        card.Add(_openSpace);
        root.Controls.Add(card);
        return root;
    }

    private Control BuildGeneral()
    {
        var root = PageRoot("Allgemein", "Darstellung, Autostart und Datenschutz.");
        var card = new Card("Verhalten", null, CardWidth);
        card.Add(_overlay);
        card.Add(_sounds);
        card.Add(_autostart);
        card.Row("Verlauf (Einträge)", _historySize, Hint("nur im Arbeitsspeicher, 0 = aus"));
        root.Controls.Add(card);

        var paths = new Card("Speicherorte", null, CardWidth);
        paths.Add(Theme.MakeLabel(AppPaths.BaseDir + (AppPaths.IsPortable ? "  (Portable-Modus)" : string.Empty), Theme.Mono, Theme.Text, CardWidth - 60));
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Card };
        row.Controls.Add(Theme.Secondary("Ordner öffnen", (_, _) => _app.OpenFolder(AppPaths.BaseDir)));
        row.Controls.Add(Theme.Secondary("Logs öffnen", (_, _) =>
        {
            Directory.CreateDirectory(AppPaths.LogDir);
            _app.OpenFolder(AppPaths.LogDir);
        }));
        paths.Add(row);
        root.Controls.Add(paths);
        return root;
    }

    private Control BuildHistory()
    {
        var root = PageRoot("Verlauf", "Doppelklick kopiert einen Eintrag in die Zwischenablage.");
        var card = new Card(width: CardWidth);

        _historyList.Columns.Clear();
        _historyList.Columns.Add("Zeit", 70);
        _historyList.Columns.Add("Engine", 70);
        _historyList.Columns.Add("Dauer", 70);
        _historyList.Columns.Add("Text", CardWidth - 44 - 230);
        _historyList.DoubleClick -= OnHistoryCopy;
        _historyList.DoubleClick += OnHistoryCopy;
        card.Add(_historyList);

        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Card };
        buttons.Controls.Add(Theme.Secondary("Kopieren", OnHistoryCopy));
        buttons.Controls.Add(Theme.Secondary("Verlauf leeren", (_, _) => _app.ClearHistory()));
        card.Add(buttons);
        root.Controls.Add(card);
        return root;
    }

    private Control BuildInfo()
    {
        var root = PageRoot("Info", "Open Source unter MIT-Lizenz. Beiträge willkommen!");
        var card = new Card("TalkDrop " + AppVersion, null, CardWidth);
        card.Add(Theme.MakeLabel("Portable Diktier-App für Windows on ARM. Whisper lokal auf der Snapdragon-NPU oder per OpenAI/Gemini – ohne Admin-Rechte.", Theme.Body, Theme.Text, CardWidth - 60));
        card.Add(Theme.MakeLabel($"Laufzeit: .NET {Environment.Version} · {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture} · {Environment.OSVersion.VersionString}", Theme.Small, Theme.Muted, CardWidth - 60));
        var links = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Card };
        links.Controls.Add(Theme.Primary("GitHub öffnen", (_, _) => OpenUrl("https://github.com/Strugglechen1337/TalkDrop")));
        links.Controls.Add(Theme.Secondary("Problem melden", (_, _) => OpenUrl("https://github.com/Strugglechen1337/TalkDrop/issues/new/choose")));
        card.Add(links);
        root.Controls.Add(card);

        var credits = new Card("Danksagungen", null, CardWidth);
        credits.Add(Theme.MakeLabel("OpenAI Whisper (MIT) · ONNX Runtime + QNN Execution Provider (MIT) · Qualcomm AI Hub Models", Theme.Small, Theme.Muted, CardWidth - 60));
        root.Controls.Add(credits);
        return root;
    }

    private static Label Hint(string text)
    {
        var label = Theme.MakeLabel(text, Theme.Small, Theme.Muted);
        label.Margin = new Padding(0, 9, 0, 0);
        return label;
    }

    // ---------------------------------------------------------------- live state

    private void OnAppChanged()
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(RefreshLive);
            return;
        }

        RefreshLive();
    }

    private void RefreshLive()
    {
        var state = _app.State;
        _homeDot.DotColor = Theme.StateColor(state);
        _homeState.Text = state switch
        {
            AppState.Recording => "Nimmt auf …",
            AppState.Listening => "Hört zu …",
            AppState.Transcribing => "Transkribiert …",
            AppState.Loading => "Lädt …",
            AppState.Error => "Fehler",
            _ => "Bereit",
        };
        _homeDetail.Text = _app.StatusText;
        _homeDictate.Text = state == AppState.Recording ? "⏹  Diktat stoppen" : "🎙  Diktat starten";
        _homeOpen.Text = _app.OpenModeActive ? "⏹  Offenen Modus beenden" : "👂  Offener Modus";
        _npuStatus.Text = _app.NpuStatus;

        _homeHistory.SuspendLayout();
        _homeHistory.Controls.Clear();
        var recent = _app.History.Take(4).ToList();
        if (recent.Count == 0)
        {
            _homeHistory.Controls.Add(Theme.MakeLabel("Noch nichts diktiert. Probier’s aus: " + DisplayHotkey(_app.Config.Hotkey), Theme.Body, Theme.Muted, CardWidth - 60));
        }

        foreach (var entry in recent)
        {
            _homeHistory.Controls.Add(Theme.MakeLabel($"{entry.Time:HH:mm}  ·  {entry.Text}", Theme.Body, Theme.Text, CardWidth - 60));
        }

        _homeHistory.ResumeLayout();

        _historyList.BeginUpdate();
        _historyList.Items.Clear();
        foreach (var entry in _app.History)
        {
            var item = new ListViewItem(new[] { entry.Time.ToString("HH:mm:ss"), entry.Engine, $"{entry.ProcessingSeconds:F1} s", entry.Text }) { Tag = entry };
            _historyList.Items.Add(item);
        }

        _historyList.EndUpdate();
    }

    private static string DisplayHotkey(string combo) =>
        HotkeyDefinition.TryParse(combo, out var hk, out _) ? hk.ToDisplayString() : combo;

    private void OnHistoryCopy(object? sender, EventArgs e)
    {
        if (_historyList.SelectedItems.Count > 0 && _historyList.SelectedItems[0].Tag is HistoryEntry entry)
        {
            Clipboard.SetText(entry.Text);
        }
    }

    // ---------------------------------------------------------------- load / save

    private void LoadValues()
    {
        var c = _app.Config;
        _hkDictate.Value = c.Hotkey;
        _hkOpen.Value = c.Hotkeys.OpenMode;
        _hkCancel.Value = c.Hotkeys.Cancel;
        _hkPaste.Value = c.Hotkeys.PasteLast;
        _hkCycle.Value = c.Hotkeys.CycleEngine;
        _hkShow.Value = c.Hotkeys.ShowWindow;
        _modePtt.Checked = c.Mode != RecordingModes.Toggle;
        _modeToggle.Checked = c.Mode == RecordingModes.Toggle;

        _engNpu.Checked = c.Engine == EngineIds.Npu;
        _engOpenAi.Checked = c.Engine == EngineIds.OpenAi;
        _engGemini.Checked = c.Engine == EngineIds.Gemini;
        _language.Text = c.Language;
        _openAiModel.Text = c.OpenAi.Model;
        _geminiModel.Text = c.Gemini.Model;
        _openAiKey.Text = string.Empty;
        _geminiKey.Text = string.Empty;
        _openAiKey.PlaceholderText = _app.Secrets.Has(EngineIds.OpenAi) ? "•••••••• gespeichert (leer lassen = behalten)" : "sk-…";
        _geminiKey.PlaceholderText = _app.Secrets.Has(EngineIds.Gemini) ? "•••••••• gespeichert (leer lassen = behalten)" : "AIza…";
        _vocabulary.Text = string.Join(Environment.NewLine, c.Vocabulary);

        _npuPerf.SelectedItem = _npuPerf.Items.Contains(c.Npu.PerformanceMode) ? c.Npu.PerformanceMode : "burst";
        _npuPreload.Checked = c.Npu.Preload;
        _npuPrompt.Checked = c.Npu.UseVocabularyPrompt;
        _npuShared.Checked = c.Npu.SharedMemory;

        _openSilence.Value = Math.Clamp(c.OpenMode.SilenceMs, 300, 5000);
        _openMinSpeech.Value = Math.Clamp(c.OpenMode.MinSpeechMs, 100, 3000);
        _openMaxSeg.Value = Math.Clamp(c.OpenMode.MaxSegmentSeconds, 5, 29);
        _openAutoStop.Value = Math.Clamp(c.OpenMode.AutoStopMinutes, 0, 240);
        _silenceThreshold.Value = (decimal)Math.Clamp(c.SilenceThreshold, 0.001f, 0.05f);
        _openSpace.Checked = c.OpenMode.AddSpace;

        _overlay.Checked = c.Ui.Overlay;
        _sounds.Checked = c.Ui.Sounds;
        _autostart.Checked = Autostart.IsEnabled;
        _historySize.Value = Math.Clamp(c.Ui.HistorySize, 0, 200);
    }

    private void Save()
    {
        var boxes = new (HotkeyBox Box, string Name)[]
        {
            (_hkDictate, "Diktat"), (_hkOpen, "Offener Modus"), (_hkCancel, "Abbrechen"),
            (_hkPaste, "Letzten Text einfügen"), (_hkCycle, "Engine wechseln"), (_hkShow, "Fenster öffnen"),
        };

        if (string.IsNullOrWhiteSpace(_hkDictate.Value))
        {
            ShowSaveError("Der Diktat-Hotkey darf nicht leer sein.");
            return;
        }

        var duplicates = boxes
            .Where(b => !string.IsNullOrWhiteSpace(b.Box.Value))
            .GroupBy(b => b.Box.Value, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(g => g.Count() > 1);
        if (duplicates is not null)
        {
            ShowSaveError($"Doppelt belegt: {string.Join(" und ", duplicates.Select(d => d.Name))}.");
            return;
        }

        var c = _app.Config;
        c.Hotkey = _hkDictate.Value;
        c.Mode = _modeToggle.Checked ? RecordingModes.Toggle : RecordingModes.PushToTalk;
        c.Hotkeys.OpenMode = _hkOpen.Value;
        c.Hotkeys.Cancel = _hkCancel.Value;
        c.Hotkeys.PasteLast = _hkPaste.Value;
        c.Hotkeys.CycleEngine = _hkCycle.Value;
        c.Hotkeys.ShowWindow = _hkShow.Value;

        c.Engine = _engOpenAi.Checked ? EngineIds.OpenAi : _engGemini.Checked ? EngineIds.Gemini : EngineIds.Npu;
        c.Language = string.IsNullOrWhiteSpace(_language.Text) ? "de" : _language.Text.Trim().ToLowerInvariant();
        c.OpenAi.Model = string.IsNullOrWhiteSpace(_openAiModel.Text) ? new OpenAiSettings().Model : _openAiModel.Text.Trim();
        c.Gemini.Model = string.IsNullOrWhiteSpace(_geminiModel.Text) ? new GeminiSettings().Model : _geminiModel.Text.Trim();
        c.Vocabulary = _vocabulary.Lines.Select(l => l.Trim()).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (!string.IsNullOrWhiteSpace(_openAiKey.Text))
        {
            _app.Secrets.Set(EngineIds.OpenAi, _openAiKey.Text.Trim());
        }

        if (!string.IsNullOrWhiteSpace(_geminiKey.Text))
        {
            _app.Secrets.Set(EngineIds.Gemini, _geminiKey.Text.Trim());
        }

        c.Npu.PerformanceMode = (string?)_npuPerf.SelectedItem ?? "burst";
        c.Npu.Preload = _npuPreload.Checked;
        c.Npu.UseVocabularyPrompt = _npuPrompt.Checked;
        c.Npu.SharedMemory = _npuShared.Checked;

        c.OpenMode.SilenceMs = (int)_openSilence.Value;
        c.OpenMode.MinSpeechMs = (int)_openMinSpeech.Value;
        c.OpenMode.MaxSegmentSeconds = (int)_openMaxSeg.Value;
        c.OpenMode.AutoStopMinutes = (int)_openAutoStop.Value;
        c.OpenMode.AddSpace = _openSpace.Checked;
        c.SilenceThreshold = (float)_silenceThreshold.Value;

        c.Ui.Overlay = _overlay.Checked;
        c.Ui.Sounds = _sounds.Checked;
        c.Ui.HistorySize = (int)_historySize.Value;

        try
        {
            if (_autostart.Checked != Autostart.IsEnabled)
            {
                Autostart.Set(_autostart.Checked);
            }

            ConfigStore.Save(c);
            _app.ApplyConfig();
            LoadValues();
            _saveStatus.ForeColor = Theme.Success;
            _saveStatus.Text = _app.HotkeyErrors.Count == 0
                ? $"✓ Gespeichert um {DateTime.Now:HH:mm:ss}"
                : "Gespeichert, aber: " + string.Join(" ", _app.HotkeyErrors);
            if (_app.HotkeyErrors.Count > 0)
            {
                _saveStatus.ForeColor = Theme.Warning;
            }
        }
        catch (Exception ex)
        {
            Log.Error("Saving settings failed", ex);
            ShowSaveError("Speichern fehlgeschlagen: " + ex.Message);
        }
    }

    private void ShowSaveError(string message)
    {
        _saveStatus.ForeColor = Theme.Danger;
        _saveStatus.Text = "⚠ " + message;
    }

    private async Task TestKeyAsync(string engine, TextBox keyBox, Label result)
    {
        var key = string.IsNullOrWhiteSpace(keyBox.Text) ? _app.Secrets.Get(engine) ?? string.Empty : keyBox.Text.Trim();
        result.ForeColor = Theme.Muted;
        result.Text = "Prüfe …";
        var (ok, message) = await ApiKeyTester.TestAsync(engine, key, _app.Config, CancellationToken.None);
        result.ForeColor = ok ? Theme.Success : Theme.Danger;
        result.Text = (ok ? "✓ " : "✗ ") + message;
    }

    private async Task DownloadAsync()
    {
        _npuProgress.Text = "Starte Download …";
        await _app.DownloadNpuModelAsync();
        _npuProgress.Text = string.Empty;
        RefreshLive();
    }

    public void SetNpuProgress(string text)
    {
        if (!IsDisposed)
        {
            _npuProgress.Text = text;
        }
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn($"Opening {url} failed: {ex.Message}");
        }
    }

    public static string AppVersion =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)
        ?? "dev";
}
