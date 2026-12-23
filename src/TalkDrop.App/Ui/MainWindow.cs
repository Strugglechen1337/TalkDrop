using System.Diagnostics;
using System.Reflection;
using TalkDrop.App.Hotkeys;
using TalkDrop.Core;
using TalkDrop.Core.Audio;
using TalkDrop.Core.Config;
using TalkDrop.Engines;
using TalkDrop.Engines.Npu;

namespace TalkDrop.App.Ui;

/// <summary>
/// Main window: sidebar navigation, live status, hotkey editor, engines with API keys, dictation styles,
/// NPU model management, hands-free mode, general settings, history and info.
/// </summary>
internal sealed class MainWindow : Form
{
    private const int CardWidth = 700;

    private readonly IAppController _app;
    private readonly ScrollPanel _content = new() { Dock = DockStyle.Fill, Padding = new Padding(28, 22, 28, 22) };
    private readonly Panel _saveBar = new() { Dock = DockStyle.Bottom, Height = 72, Padding = new Padding(32, 14, 32, 10) };
    private readonly Label _saveStatus = Theme.MakeLabel(string.Empty, Theme.Small, Theme.Muted);
    private readonly List<(NavButton Button, string Key)> _nav = new();
    private readonly Dictionary<string, Func<Control>> _pages = new();
    private readonly HashSet<string> _settingsPages = ["hotkeys", "engines", "styles", "npu", "open", "general"];
    private string _current = "home";

    // ---- hotkeys
    private readonly HotkeyBox _hkDictate = new();
    private readonly HotkeyBox _hkOpen = new();
    private readonly HotkeyBox _hkCancel = new(allowNoModifier: true);
    private readonly HotkeyBox _hkPaste = new();
    private readonly HotkeyBox _hkCycle = new();
    private readonly HotkeyBox _hkStyle = new();
    private readonly HotkeyBox _hkRewrite = new();
    private readonly HotkeyBox _hkShow = new();
    private readonly RadioButton _modePtt = Radio("Halten zum Sprechen (Push-to-Talk)");
    private readonly RadioButton _modeToggle = Radio("Einmal drücken = Start, nochmal = Stopp");

    // ---- engines
    private readonly RadioButton _engNpu = Radio("NPU – lokal auf dem Snapdragon (empfohlen, Audio bleibt auf dem Gerät)", bold: true);
    private readonly RadioButton _engOpenAi = Radio("OpenAI – Cloud", bold: true);
    private readonly RadioButton _engGemini = Radio("Google Gemini – Cloud", bold: true);
    private readonly TextBox _language = Theme.MakeTextBox(80);
    private readonly TextBox _openAiModel = Theme.MakeTextBox(240);
    private readonly TextBox _openAiKey = Theme.MakeTextBox(330, password: true);
    private readonly Label _openAiTest = Theme.MakeLabel(string.Empty, Theme.Small, Theme.Muted);
    private readonly TextBox _geminiModel = Theme.MakeTextBox(240);
    private readonly TextBox _geminiKey = Theme.MakeTextBox(330, password: true);
    private readonly Label _geminiTest = Theme.MakeLabel(string.Empty, Theme.Small, Theme.Muted);
    private readonly TextBox _claudeKey = Theme.MakeTextBox(330, password: true);
    private readonly Label _claudeTest = Theme.MakeLabel(string.Empty, Theme.Small, Theme.Muted);
    private readonly TextBox _vocabulary = MultiLine(96);

    // ---- styles & commands
    private readonly RadioButton[] _styleRadios = DictationStyles.All.Select(s => Radio(DictationStyles.Label(s))).ToArray();
    private readonly CheckBox _ppResetAfterUse = Theme.Check("Nach jedem Diktat / Auswahl-Umformulieren automatisch zum Standard-Stil zurückkehren");
    private readonly ComboBox _ppDefaultStyle = Theme.Combo(DictationStyles.All.Select(DictationStyles.Label).ToArray());
    private readonly ComboBox _ppProvider = Theme.Combo("OpenAI", "Gemini", "Claude");
    private readonly TextBox _ppOpenAiModel = Theme.MakeTextBox(240);
    private readonly TextBox _ppGeminiModel = Theme.MakeTextBox(240);
    private readonly TextBox _ppClaudeModel = Theme.MakeTextBox(240);
    private readonly TextBox _ppCustom = MultiLine(80);
    private readonly CheckBox _vcEnabled = Theme.Check("Sprachbefehle: „neue Zeile“, „neuer Absatz“, „Aufzählungspunkt“");
    private readonly CheckBox _vcPunct = Theme.Check("Gesprochene Satzzeichen umwandeln („Komma“, „Punkt“, „Fragezeichen“ …)");

    // ---- npu
    private readonly ComboBox _npuVariant = Theme.Combo(NpuModelStore.Variants.Select(v => $"{v.Label} ({v.Size})").ToArray());
    private readonly Label _npuVariantHint = Theme.MakeLabel(string.Empty, Theme.Small, Theme.Muted);
    private readonly ComboBox _npuPerf = Theme.Combo("burst", "sustained_high_performance", "high_performance", "balanced", "power_saver");
    private readonly CheckBox _npuPreload = Theme.Check("Modell beim Start laden (erstes Diktat ohne Wartezeit)");
    private readonly CheckBox _npuPrompt = Theme.Check("Vokabelliste als Whisper-Prompt nutzen (bessere Schreibweise von Fachbegriffen)");
    private readonly CheckBox _npuShared = Theme.Check("Zero-Copy-Speicher zwischen CPU und NPU (schneller, fällt automatisch zurück)");
    private readonly CheckBox _npuPreview = Theme.Check("Live-Vorschau des Textes während der Aufnahme");
    private readonly Label _npuStatus = Theme.MakeLabel(string.Empty, Theme.Body, Theme.Text, CardWidth - 60);
    private readonly Label _npuProgress = Theme.MakeLabel(string.Empty, Theme.Small, Theme.Muted);

    // ---- open mode
    private readonly NumericUpDown _openSilence = Theme.Number(300, 5000, 100);
    private readonly NumericUpDown _openMinSpeech = Theme.Number(100, 3000, 50);
    private readonly NumericUpDown _openMaxSeg = Theme.Number(5, 29, 1);
    private readonly NumericUpDown _openAutoStop = Theme.Number(0, 240, 1);
    private readonly NumericUpDown _silenceThreshold = Theme.Number(0.001m, 0.05m, 0.001m, 3);
    private readonly CheckBox _openSpace = Theme.Check("Leerzeichen zwischen aufeinanderfolgenden Sätzen einfügen");
    private readonly CheckBox _openSilero = Theme.Check("Neuronale Spracherkennung (Silero VAD) – ignoriert Tastatur und Hintergrundgespräche besser");
    private readonly CheckBox _openLock = Theme.Check("Beim Sperren von Windows automatisch beenden");

    // ---- general
    private readonly ComboBox _mic = Theme.Combo();
    private readonly ProgressBar _micLevel = new() { Width = 240, Height = 10, Maximum = 100, Style = ProgressBarStyle.Continuous, Margin = new Padding(0, 14, 8, 4) };
    private readonly ComboBox _insertMode = Theme.Combo("Automatisch (Remote-Sitzungen tippen, sonst einfügen)", "Immer einfügen (Zwischenablage)", "Immer tippen (ohne Zwischenablage)");
    private readonly TextBox _typeApps = Theme.MakeTextBox(400);
    private readonly ComboBox _typedNewline = Theme.Combo("Umschalt+Enter (sicher in Chats)", "Enter");
    private readonly CheckBox _overlay = Theme.Check("Status-Anzeige unten am Bildschirm während Aufnahme/Transkription");
    private readonly CheckBox _sounds = Theme.Check("Kurze Töne bei Start/Stopp");
    private readonly CheckBox _autostart = Theme.Check("Mit Windows starten (nur für diesen Benutzer, ohne Admin)");

    // ---- info / updater
    private readonly Label _infoUpdateLabel = Theme.MakeLabel("Du nutzt die aktuelle Version.", Theme.Body, Theme.Muted, CardWidth - 60);
    private Button? _installUpdateBtn;
    private Button? _checkUpdateBtn;
    private readonly CheckBox _updates = Theme.Check("Beim Start auf neue Versionen prüfen (GitHub)");
    private readonly ComboBox _theme = Theme.Combo("Wie Windows", "Hell", "Dunkel", "Cyberpunk (Neon)", "Matrix (Terminal)", "Synthwave (Sunset)");
    private readonly NumericUpDown _historySize = Theme.Number(0, 200, 5);

    // ---- live
    private readonly StatusDot _homeDot = new();
    private readonly Label _homeState = Theme.MakeLabel(string.Empty, Theme.Big);
    private readonly Label _homeDetail = Theme.MakeLabel(string.Empty, Theme.Body, Theme.Muted, CardWidth - 60);
    private readonly Label _homeStyle = Theme.MakeLabel(string.Empty, Theme.BodyBold, Theme.Accent);
    private readonly ComboBox _homeEnginePicker = Theme.Combo("NPU (lokal)", "OpenAI (Cloud)", "Gemini (Cloud)");
    private readonly ComboBox _homeStylePicker = Theme.Combo(DictationStyles.All.Select(DictationStyles.Label).ToArray());
    private bool _syncingHomePickers;
    private readonly Button _homeDictate;
    private readonly Button _homeOpen;
    private readonly FlowLayoutPanel _homeHistory = new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true };
    private readonly ListView _historyList = new() { View = View.Details, FullRowSelect = true, Width = CardWidth - 44, Height = 380, Font = Theme.Body, BorderStyle = BorderStyle.None, HeaderStyle = ColumnHeaderStyle.Nonclickable };

    public MainWindow(IAppController app)
    {
        _app = app;
        Text = "TalkDrop";
        Icon = AppIcon.Window;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1020, 780);
        MinimumSize = new Size(940, 640);
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Body;
        AutoScaleMode = AutoScaleMode.Dpi;

        _content.BackColor = Theme.Background;
        _saveBar.BackColor = Theme.Card;
        _homeHistory.BackColor = Theme.Card;
        _historyList.BackColor = Theme.Card;
        _historyList.ForeColor = Theme.Text;

        _homeDictate = Theme.Primary("🎙  Diktat starten", (_, _) => _app.ToggleDictation());
        _homeOpen = Theme.Secondary("👂  Offener Modus", (_, _) => _app.ToggleOpenMode());

        foreach (var box in new[] { _hkDictate, _hkOpen, _hkCancel, _hkPaste, _hkCycle, _hkStyle, _hkRewrite, _hkShow })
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

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyTitleBar(this);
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
        _content.AutoScrollPosition = Point.Empty;
        _content.Controls.Clear();
        var page = factory();
        page.Location = new Point(_content.Padding.Left, _content.Padding.Top);
        _content.Controls.Add(page);
        _content.ResumeLayout(performLayout: true);
        _content.AutoScrollPosition = Point.Empty;
        _saveBar.Visible = _settingsPages.Contains(key);
        RefreshLive();
    }

    // ---------------------------------------------------------------- chrome

    private static RadioButton Radio(string text, bool bold = false) => new()
    {
        Text = text,
        AutoSize = true,
        Font = bold ? Theme.BodyBold : Theme.Body,
        ForeColor = Theme.Text,
        Margin = new Padding(0, 5, 0, 5),
        UseMnemonic = false,
    };

    private static TextBox MultiLine(int height) => new()
    {
        Multiline = true,
        Width = CardWidth - 48,
        Height = height,
        ScrollBars = ScrollBars.Vertical,
        Font = Theme.Body,
        BorderStyle = BorderStyle.FixedSingle,
        AcceptsReturn = true,
        BackColor = Theme.Input,
        ForeColor = Theme.Text,
    };

    private void BuildChrome()
    {
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 220, BackColor = Theme.Sidebar };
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
            ("styles", "✍", "Stile & Befehle"),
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
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Card };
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

    private static FlowLayoutPanel ButtonRow(params Control[] buttons)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Card };
        row.Controls.AddRange(buttons);
        return row;
    }

    private void RegisterPages()
    {
        _pages["home"] = BuildHome;
        _pages["hotkeys"] = BuildHotkeys;
        _pages["engines"] = BuildEngines;
        _pages["styles"] = BuildStyles;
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
        _homeEnginePicker.SelectedIndexChanged -= OnHomeEngineChanged;
        _homeEnginePicker.SelectedIndexChanged += OnHomeEngineChanged;
        status.Row("Engine", _homeEnginePicker, Hint("Schnellwechsel: " + DisplayHotkey(_app.Config.Hotkeys.CycleEngine)));
        _homeStylePicker.SelectedIndexChanged -= OnHomeStyleChanged;
        _homeStylePicker.SelectedIndexChanged += OnHomeStyleChanged;
        status.Row("Stil", _homeStylePicker, Hint("Schnellwechsel: " + DisplayHotkey(_app.Config.Hotkeys.CycleStyle)));
        var actions = ButtonRow(_homeDictate, _homeOpen);
        actions.Margin = new Padding(0, 10, 0, 0);
        status.Add(actions);
        root.Controls.Add(status);

        if (_app.UpdateInfo is { } update)
        {
            var card = new Card("Update verfügbar", update, CardWidth);
            card.Add(_app.UpdateAvailable
                ? Theme.Primary("Jetzt aktualisieren", async (_, _) => await _app.InstallUpdateAsync())
                : Theme.Primary("Zur Download-Seite", (_, _) => OpenUrl(_app.UpdateUrl ?? "https://github.com/Strugglechen1337/TalkDrop/releases")));
            root.Controls.Add(card);
        }

        var keys = new Card("Hotkeys", "Funktionieren global in jeder Anwendung.", CardWidth);
        AddHotkeyLine(keys, "Diktat", _app.Config.Hotkey, _app.Config.Mode == RecordingModes.Toggle ? "drücken = Start/Stopp" : "halten und sprechen");
        AddHotkeyLine(keys, "Offener Modus", _app.Config.Hotkeys.OpenMode, "hört dauerhaft zu");
        AddHotkeyLine(keys, "Abbrechen", _app.Config.Hotkeys.Cancel, "verwirft die Aufnahme");
        AddHotkeyLine(keys, "Letzten Text einfügen", _app.Config.Hotkeys.PasteLast, string.Empty);
        AddHotkeyLine(keys, "Engine wechseln", _app.Config.Hotkeys.CycleEngine, "NPU → OpenAI → Gemini");
        AddHotkeyLine(keys, "Stil wechseln", _app.Config.Hotkeys.CycleStyle, "Normal → Korrigiert → Ticket …");
        AddHotkeyLine(keys, "Auswahl umformulieren", _app.Config.Hotkeys.RewriteSelection, "markierten Text mit Stil korrigieren");
        AddHotkeyLine(keys, "Fenster öffnen", _app.Config.Hotkeys.ShowWindow, string.Empty);
        keys.Add(Theme.Secondary("Hotkeys ändern", (_, _) => Navigate("hotkeys")));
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
        chip.Size = new Size(210, 28);
        chip.TextAlign = ContentAlignment.MiddleLeft;
        card.Row(caption, chip, Hint(hint));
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
        more.Row("Stil wechseln", _hkStyle, Hint("Normal → Korrigiert → Ticket → …"));
        more.Row("Auswahl umformulieren", _hkRewrite, Hint("markierten Text per aktivem Stil (bei Normal: Korrigiert)"));
        more.Row("Fenster öffnen", _hkShow);
        more.Add(Theme.Secondary("Standardwerte", (_, _) =>
        {
            var defaults = new AppConfig();
            _hkDictate.Value = defaults.Hotkey;
            _hkOpen.Value = defaults.Hotkeys.OpenMode;
            _hkCancel.Value = defaults.Hotkeys.Cancel;
            _hkPaste.Value = defaults.Hotkeys.PasteLast;
            _hkCycle.Value = defaults.Hotkeys.CycleEngine;
            _hkStyle.Value = defaults.Hotkeys.CycleStyle;
            _hkRewrite.Value = defaults.Hotkeys.RewriteSelection;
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

        var openAi = new Card("OpenAI", "Transkription über /v1/audio/transcriptions. Key unter platform.openai.com.", CardWidth);
        openAi.Row("Modell", _openAiModel);
        openAi.Row("API-Key", _openAiKey, Theme.Secondary("Testen", async (_, _) => await TestKeyAsync(EngineIds.OpenAi, _openAiKey, _openAiTest)));
        openAi.Add(_openAiTest);
        root.Controls.Add(openAi);

        var gemini = new Card("Google Gemini", "generateContent mit Audio. Key unter aistudio.google.com.", CardWidth);
        gemini.Row("Modell", _geminiModel);
        gemini.Row("API-Key", _geminiKey, Theme.Secondary("Testen", async (_, _) => await TestKeyAsync(EngineIds.Gemini, _geminiKey, _geminiTest)));
        gemini.Add(_geminiTest);
        root.Controls.Add(gemini);

        var claude = new Card("Anthropic Claude (nur für Diktat-Stile)", "Kein Audio-Upload – nur für Stile wie „Korrigiert“, „E-Mail“ oder „Ticket“ in Kombination mit NPU/Cloud. Key unter console.anthropic.com.", CardWidth);
        claude.Row("API-Key", _claudeKey, Theme.Secondary("Testen", async (_, _) => await TestKeyAsync(EngineIds.Claude, _claudeKey, _claudeTest)));
        claude.Add(_claudeTest);
        root.Controls.Add(claude);

        var vocab = new Card("Vokabular", "Ein Begriff pro Zeile. Hilft allen Engines bei der Schreibweise von Fachbegriffen.", CardWidth);
        vocab.Add(_vocabulary);
        root.Controls.Add(vocab);
        return root;
    }

    private Control BuildStyles()
    {
        var root = PageRoot("Stile & Befehle", "Ein Stil korrigiert oder formt das Diktat per KI um – von „Korrigiert“ (nur Fehler und Füllwörter) bis zum Ticket-Eintrag. Wechsel per Hotkey – das Overlay zeigt den aktiven Stil.");

        var styles = new Card("Aktiver Stil", "„Normal“ fügt den erkannten Text direkt ein. Alle anderen Stile senden den Text (nicht das Audio) an das gewählte Sprachmodell.", CardWidth);
        foreach (var radio in _styleRadios)
        {
            styles.Add(radio);
        }

        styles.Add(Theme.MakeLabel("Eigener Prompt", Theme.BodyBold, Theme.Text));
        styles.Add(_ppCustom);
        styles.Add(_ppResetAfterUse);
        styles.Row("Standard-Stil", _ppDefaultStyle, Hint("zu diesem Stil wird zurückgewechselt"));
        root.Controls.Add(styles);

        var provider = new Card("Sprachmodell für Stile", "Nutzt den API-Key des jeweiligen Anbieters (Seite „Engines & API-Keys“).", CardWidth);
        provider.Row("Anbieter", _ppProvider);
        provider.Row("OpenAI-Modell", _ppOpenAiModel);
        provider.Row("Gemini-Modell", _ppGeminiModel);
        provider.Row("Claude-Modell", _ppClaudeModel);
        root.Controls.Add(provider);

        var commands = new Card("Sprachbefehle", "Werden lokal umgesetzt, auch ohne Stil.", CardWidth);
        commands.Add(_vcEnabled);
        commands.Add(_vcPunct);
        commands.Add(Theme.MakeLabel("Beispiel: „Hallo Team neuer Absatz der Server läuft wieder“ →\nHallo Team\n\nDer Server läuft wieder", Theme.Small, Theme.Muted, CardWidth - 60));
        root.Controls.Add(commands);
        return root;
    }

    private Control BuildNpu()
    {
        var root = PageRoot("NPU (Snapdragon)", "Whisper läuft lokal auf der Hexagon-NPU. Keine Cloud, kein Datenabfluss. Die Modelle sind für den Snapdragon X2 Elite gebaut.");

        var status = new Card("Modell", null, CardWidth);
        _npuVariant.Width = 300;
        _npuVariant.SelectedIndexChanged -= OnNpuVariantChanged;
        _npuVariant.SelectedIndexChanged += OnNpuVariantChanged;
        _npuVariantHint.Margin = new Padding(0, 9, 0, 0);
        UpdateNpuVariantHint();
        status.Row("Variante", _npuVariant, _npuVariantHint);
        status.Add(_npuStatus);
        status.Add(ButtonRow(
            Theme.Primary("Modell herunterladen", async (_, _) => await DownloadAsync()),
            Theme.Secondary("Modellordner öffnen", (_, _) =>
            {
                var dir = NpuModelStore.ResolveDirectory(SelectedNpuSettings());
                Directory.CreateDirectory(dir);
                _app.OpenFolder(dir);
            })));
        status.Add(_npuProgress);
        status.Add(Theme.MakeLabel("Erst Variante wählen und speichern, dann herunterladen. Kein Internetzugriff auf Qualcomm? ZIP im Browser laden und in den Modellordner legen – TalkDrop entpackt es selbst.", Theme.Small, Theme.Muted, CardWidth - 60));
        root.Controls.Add(status);

        var perf = new Card("Leistung", null, CardWidth);
        perf.Row("Performance-Modus", _npuPerf);
        perf.Add(_npuPreload);
        perf.Add(_npuShared);
        perf.Add(_npuPreview);
        perf.Add(_npuPrompt);
        root.Controls.Add(perf);
        return root;
    }

    private Control BuildOpenMode()
    {
        var root = PageRoot("Offener Modus", "Einmal per Hotkey starten – TalkDrop hört zu und fügt nach jeder Sprechpause den Text ein. Nochmal drücken oder Esc beendet.");

        var card = new Card("Pausen-Erkennung", null, CardWidth);
        card.Add(_openSilero);
        card.Row("Pause bis Einfügen", _openSilence, Hint("ms"));
        card.Row("Mindest-Sprechdauer", _openMinSpeech, Hint("ms – kürzere Geräusche werden ignoriert"));
        card.Row("Max. Satzlänge", _openMaxSeg, Hint("Sekunden"));
        card.Row("Automatisch beenden", _openAutoStop, Hint("Minuten ohne Sprache (0 = nie)"));
        card.Row("Stille-Schwelle", _silenceThreshold, Hint("RMS – höher bei lauter Umgebung"));
        card.Add(_openSpace);
        card.Add(_openLock);
        root.Controls.Add(card);
        return root;
    }

    private Control BuildGeneral()
    {
        var root = PageRoot("Allgemein", "Mikrofon, Einfügen, Darstellung und Datenschutz.");

        var mic = new Card("Mikrofon", null, CardWidth);
        mic.Row("Gerät", _mic, Theme.Secondary("Testen", async (_, _) => await TestMicrophoneAsync()));
        mic.Row("Pegel", _micLevel);
        root.Controls.Add(mic);

        var insert = new Card("Einfügen", "In Citrix-, RDP- oder VDI-Sitzungen ohne Zwischenablage-Umleitung tippt TalkDrop den Text Zeichen für Zeichen.", CardWidth);
        insert.Row("Methode", _insertMode);
        insert.Row("Tippen in Apps", _typeApps);
        insert.Add(Hint("Prozessnamen ohne .exe, kommagetrennt (z. B. wfica32, mstsc, msrdc)"));
        insert.Row("Zeilenumbruch beim Tippen", _typedNewline);
        root.Controls.Add(insert);

        var card = new Card("Verhalten & Darstellung", null, CardWidth);
        card.Row("Design", _theme, Theme.Secondary("Overlay testen", (_, _) => _app.PreviewOverlay(SelectedThemeId())));
        card.Add(_overlay);
        card.Add(_sounds);
        card.Add(_autostart);
        card.Add(_updates);
        card.Row("Verlauf (Einträge)", _historySize, Hint("nur im Arbeitsspeicher, 0 = aus"));
        root.Controls.Add(card);

        var paths = new Card("Speicherorte & Backup", "Export enthält alle Einstellungen, Hotkeys, Stile und dein Vokabular – niemals deine API-Keys.", CardWidth);
        paths.Add(Theme.MakeLabel(AppPaths.BaseDir + (AppPaths.IsPortable ? "  (Portable-Modus)" : string.Empty), Theme.Mono, Theme.Text, CardWidth - 60));
        paths.Add(ButtonRow(
            Theme.Secondary("Ordner öffnen", (_, _) => _app.OpenFolder(AppPaths.BaseDir)),
            Theme.Secondary("Logs öffnen", (_, _) =>
            {
                Directory.CreateDirectory(AppPaths.LogDir);
                _app.OpenFolder(AppPaths.LogDir);
            }),
            Theme.Secondary("Exportieren …", OnExportConfig),
            Theme.Secondary("Importieren …", OnImportConfig)));
        root.Controls.Add(paths);
        return root;
    }

    private Control BuildHistory()
    {
        var root = PageRoot("Verlauf", "Doppelklick kopiert den eingefügten Text. Rechtsklick oder Button kopiert auf Wunsch den Original-NPU-Text.");
        var card = new Card(width: CardWidth);

        _historyList.Columns.Clear();
        _historyList.Columns.Add("Zeit", 68);
        _historyList.Columns.Add("Engine / Stil", 130);
        _historyList.Columns.Add("Dauer", 62);
        _historyList.Columns.Add("Text", CardWidth - 44 - 270);
        _historyList.DoubleClick -= OnHistoryCopy;
        _historyList.DoubleClick += OnHistoryCopy;

        var ctx = new ContextMenuStrip { Font = Theme.Body };
        ctx.Items.Add("Text kopieren", null, OnHistoryCopy);
        ctx.Items.Add("Originaltext (ohne Stil) kopieren", null, OnHistoryCopyRaw);
        _historyList.ContextMenuStrip = ctx;

        card.Add(_historyList);
        card.Add(ButtonRow(
            Theme.Secondary("Kopieren", OnHistoryCopy),
            Theme.Secondary("Originaltext kopieren", OnHistoryCopyRaw),
            Theme.Secondary("Verlauf leeren", (_, _) => _app.ClearHistory())));
        root.Controls.Add(card);
        return root;
    }

    private Control BuildInfo()
    {
        var root = PageRoot("Info", "Open Source unter MIT-Lizenz. Beiträge willkommen!");
        var card = new Card("TalkDrop " + AppVersion, null, CardWidth);
        _infoUpdateLabel.Text = _app.UpdateInfo ?? "Du nutzt die aktuelle Version.";
        card.Add(_infoUpdateLabel);
        card.Add(Theme.MakeLabel("Portable Diktier-App für Windows. Whisper lokal auf der Snapdragon-NPU oder per OpenAI/Gemini – ohne Admin-Rechte.", Theme.Body, Theme.Text, CardWidth - 60));
        card.Add(Theme.MakeLabel($"Laufzeit: .NET {Environment.Version} · {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture} · {Environment.OSVersion.VersionString}", Theme.Small, Theme.Muted, CardWidth - 60));

        _installUpdateBtn = Theme.Primary("Jetzt aktualisieren", async (_, _) => await _app.InstallUpdateAsync());
        _installUpdateBtn.Visible = _app.UpdateAvailable;
        _installUpdateBtn.Enabled = !_app.UpdateBusy;

        _checkUpdateBtn = Theme.Secondary("Nach Updates suchen", async (_, _) => await _app.CheckForUpdatesManualAsync());
        _checkUpdateBtn.Enabled = !_app.UpdateBusy;

        card.Add(ButtonRow(
            _installUpdateBtn,
            _checkUpdateBtn,
            Theme.Secondary("Releases", (_, _) => OpenUrl(_app.UpdateUrl ?? "https://github.com/Strugglechen1337/TalkDrop/releases")),
            Theme.Secondary("GitHub öffnen", (_, _) => OpenUrl("https://github.com/Strugglechen1337/TalkDrop"))));
        root.Controls.Add(card);

        var credits = new Card("Danksagungen", null, CardWidth);
        credits.Add(Theme.MakeLabel("OpenAI Whisper (MIT) · Silero VAD (MIT) · ONNX Runtime + QNN Execution Provider (MIT) · Qualcomm AI Hub Models", Theme.Small, Theme.Muted, CardWidth - 60));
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
        var engineIdx = _app.Config.Engine switch
        {
            EngineIds.OpenAi => 1,
            EngineIds.Gemini => 2,
            _ => 0,
        };
        var styleIdx = Math.Max(0, Array.IndexOf(DictationStyles.All, _app.Config.PostProcess.Style));
        _syncingHomePickers = true;
        if (_homeEnginePicker.SelectedIndex != engineIdx)
        {
            _homeEnginePicker.SelectedIndex = engineIdx;
        }

        if (_homeStylePicker.SelectedIndex != styleIdx)
        {
            _homeStylePicker.SelectedIndex = styleIdx;
        }

        _syncingHomePickers = false;

        _engNpu.Checked = engineIdx == 0;
        _engOpenAi.Checked = engineIdx == 1;
        _engGemini.Checked = engineIdx == 2;

        for (var i = 0; i < _styleRadios.Length; i++)
        {
            _styleRadios[i].Checked = i == styleIdx;
        }

        _homeStyle.Text = _app.Config.PostProcess.Style == DictationStyles.Normal
            ? string.Empty
            : $"✍ Stil: {DictationStyles.Label(_app.Config.PostProcess.Style)}";
        _homeDictate.Text = state == AppState.Recording ? "⏹  Diktat stoppen" : "🎙  Diktat starten";
        _homeOpen.Text = _app.OpenModeActive ? "⏹  Offenen Modus beenden" : "👂  Offener Modus";
        _npuStatus.Text = _app.NpuStatus;
        _infoUpdateLabel.Text = _app.UpdateInfo ?? "Du nutzt die aktuelle Version.";
        if (_installUpdateBtn is not null)
        {
            _installUpdateBtn.Visible = _app.UpdateAvailable;
            _installUpdateBtn.Enabled = !_app.UpdateBusy;
        }

        if (_checkUpdateBtn is not null)
        {
            _checkUpdateBtn.Enabled = !_app.UpdateBusy;
        }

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

    private string SelectedThemeId() => _theme.SelectedIndex switch
    {
        1 => "light",
        2 => "dark",
        3 => "cyberpunk",
        4 => "matrix",
        5 => "synthwave",
        _ => "auto",
    };

    private void OnNpuVariantChanged(object? sender, EventArgs e) => UpdateNpuVariantHint();

    private void UpdateNpuVariantHint()
    {
        var idx = Math.Clamp(_npuVariant.SelectedIndex, 0, NpuModelStore.Variants.Length - 1);
        _npuVariantHint.Text = NpuModelStore.Variants[idx].Description;
    }

    private void OnHomeEngineChanged(object? sender, EventArgs e)
    {
        if (_syncingHomePickers || _homeEnginePicker.SelectedIndex < 0)
        {
            return;
        }

        var id = _homeEnginePicker.SelectedIndex switch
        {
            1 => EngineIds.OpenAi,
            2 => EngineIds.Gemini,
            _ => EngineIds.Npu,
        };
        _app.SwitchEngine(id);
    }

    private void OnHomeStyleChanged(object? sender, EventArgs e)
    {
        if (_syncingHomePickers || _homeStylePicker.SelectedIndex < 0)
        {
            return;
        }

        _app.SwitchStyle(DictationStyles.All[_homeStylePicker.SelectedIndex]);
    }

    private static string DisplayHotkey(string combo) =>
        HotkeyDefinition.TryParse(combo, out var hk, out _) ? hk.ToDisplayString() : combo;

    private void OnExportConfig(object? sender, EventArgs e)
    {
        using var dlg = new SaveFileDialog
        {
            Title = "TalkDrop-Einstellungen exportieren",
            Filter = "JSON-Dateien (*.json)|*.json",
            FileName = "talkdrop-config.json",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            ConfigStore.ExportTo(_app.Config, dlg.FileName);
            _saveStatus.ForeColor = Theme.Success;
            _saveStatus.Text = "✓ Einstellungen exportiert (ohne API-Keys).";
        }
        catch (Exception ex)
        {
            _saveStatus.ForeColor = Theme.Danger;
            _saveStatus.Text = "Export fehlgeschlagen: " + ex.Message;
        }
    }

    private void OnImportConfig(object? sender, EventArgs e)
    {
        using var dlg = new OpenFileDialog
        {
            Title = "TalkDrop-Einstellungen importieren",
            Filter = "JSON-Dateien (*.json)|*.json",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var imported = ConfigStore.ImportFrom(dlg.FileName);
            imported.KeepAudio = _app.Config.KeepAudio; // debug switch, never comes from a file
            var addresses = EndpointGuard.FindChanged(imported, _app.Config);
            if (addresses.Count > 0)
            {
                var answer = MessageBox.Show(this,
                    "Diese Datei ändert Server-Adressen:\n\n" + string.Join("\n", addresses) +
                    "\n\nDeine Diktate und API-Keys würden dorthin geschickt. Nur übernehmen, wenn du diese Adressen kennst." +
                    "\n\nJa = Adressen übernehmen\nNein = importieren, aber bisherige Adressen behalten",
                    "TalkDrop: Fremde Server-Adressen", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (answer == DialogResult.Cancel)
                {
                    return;
                }

                if (answer != DialogResult.Yes)
                {
                    EndpointGuard.KeepCurrent(imported, _app.Config);
                }
            }

            _app.ReplaceConfig(imported);
            if (!IsDisposed)
            {
                LoadValues();
                RefreshLive();
                _saveStatus.ForeColor = Theme.Success;
                _saveStatus.Text = "✓ Einstellungen importiert (API-Keys bleiben unverändert).";
            }
        }
        catch (Exception ex)
        {
            _saveStatus.ForeColor = Theme.Danger;
            _saveStatus.Text = "Import fehlgeschlagen: " + ex.Message;
        }
    }

    private void OnHistoryCopy(object? sender, EventArgs e)
    {
        if (_historyList.SelectedItems.Count > 0 && _historyList.SelectedItems[0].Tag is HistoryEntry entry)
        {
            Clipboard.SetText(entry.Text);
        }
    }

    private void OnHistoryCopyRaw(object? sender, EventArgs e)
    {
        if (_historyList.SelectedItems.Count > 0 && _historyList.SelectedItems[0].Tag is HistoryEntry entry)
        {
            Clipboard.SetText(entry.RawText ?? entry.Text);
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
        _hkStyle.Value = c.Hotkeys.CycleStyle;
        _hkRewrite.Value = c.Hotkeys.RewriteSelection;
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
        _claudeKey.Text = string.Empty;
        _openAiKey.PlaceholderText = _app.Secrets.Has(EngineIds.OpenAi) ? "•••••••• gespeichert (leer lassen = behalten)" : "sk-…";
        _geminiKey.PlaceholderText = _app.Secrets.Has(EngineIds.Gemini) ? "•••••••• gespeichert (leer lassen = behalten)" : "AIza…";
        _claudeKey.PlaceholderText = _app.Secrets.Has(EngineIds.Claude) ? "•••••••• gespeichert (leer lassen = behalten)" : "sk-ant-…";
        _vocabulary.Text = string.Join(Environment.NewLine, c.Vocabulary);

        var styleIndex = Math.Max(0, Array.IndexOf(DictationStyles.All, c.PostProcess.Style));
        for (var i = 0; i < _styleRadios.Length; i++)
        {
            _styleRadios[i].Checked = i == styleIndex;
        }

        _ppProvider.SelectedIndex = c.PostProcess.Provider switch
        {
            EngineIds.Gemini => 1,
            EngineIds.Claude => 2,
            _ => 0,
        };
        _ppOpenAiModel.Text = c.PostProcess.OpenAiModel;
        _ppGeminiModel.Text = c.PostProcess.GeminiModel;
        _ppClaudeModel.Text = c.PostProcess.ClaudeModel;
        _ppCustom.Text = c.PostProcess.CustomPrompt;
        _ppResetAfterUse.Checked = c.PostProcess.ResetToDefaultAfterUse;
        var defaultIdx = Array.IndexOf(DictationStyles.All, c.PostProcess.DefaultStyle);
        _ppDefaultStyle.SelectedIndex = defaultIdx >= 0 ? defaultIdx : Array.IndexOf(DictationStyles.All, DictationStyles.Corrected);
        _vcEnabled.Checked = c.VoiceCommands.Enabled;
        _vcPunct.Checked = c.VoiceCommands.SpokenPunctuation;

        _npuVariant.SelectedIndex = Math.Max(0, Array.FindIndex(NpuModelStore.Variants, v => v.Id == NpuModelStore.GetVariant(c.Npu.ModelVariant).Id));
        UpdateNpuVariantHint();
        _npuPerf.SelectedItem = _npuPerf.Items.Contains(c.Npu.PerformanceMode) ? c.Npu.PerformanceMode : "burst";
        _npuPreload.Checked = c.Npu.Preload;
        _npuPrompt.Checked = c.Npu.UseVocabularyPrompt;
        _npuShared.Checked = c.Npu.SharedMemory;
        _npuPreview.Checked = c.Npu.LivePreview;

        _openSilence.Value = Math.Clamp(c.OpenMode.SilenceMs, 300, 5000);
        _openMinSpeech.Value = Math.Clamp(c.OpenMode.MinSpeechMs, 100, 3000);
        _openMaxSeg.Value = Math.Clamp(c.OpenMode.MaxSegmentSeconds, 5, 29);
        _openAutoStop.Value = Math.Clamp(c.OpenMode.AutoStopMinutes, 0, 240);
        _silenceThreshold.Value = (decimal)Math.Clamp(c.SilenceThreshold, 0.001f, 0.05f);
        _openSpace.Checked = c.OpenMode.AddSpace;
        _openSilero.Checked = c.OpenMode.UseSileroVad;
        _openLock.Checked = c.OpenMode.StopOnLock;

        _mic.Items.Clear();
        _mic.Items.Add("Windows-Standard");
        foreach (var device in SafeDevices())
        {
            _mic.Items.Add(device);
        }

        var micIndex = _mic.Items.IndexOf(c.Microphone);
        _mic.SelectedIndex = string.IsNullOrWhiteSpace(c.Microphone) || micIndex < 0 ? 0 : micIndex;

        _insertMode.SelectedIndex = c.Insert.Mode switch
        {
            InsertModes.Paste => 1,
            InsertModes.Type => 2,
            _ => 0,
        };
        _typeApps.Text = string.Join(", ", c.Insert.TypeInApps);
        _typedNewline.SelectedIndex = c.Insert.TypedNewline == "enter" ? 1 : 0;

        _overlay.Checked = c.Ui.Overlay;
        _sounds.Checked = c.Ui.Sounds;
        _autostart.Checked = Autostart.IsEnabled;
        _updates.Checked = c.Ui.CheckUpdates;
        _theme.SelectedIndex = c.Ui.Theme switch
        {
            "light" => 1,
            "dark" => 2,
            "cyberpunk" => 3,
            "matrix" => 4,
            "synthwave" => 5,
            _ => 0,
        };
        _historySize.Value = Math.Clamp(c.Ui.HistorySize, 0, 200);
    }

    private static List<string> SafeDevices()
    {
        try
        {
            return WaveInRecorder.ListDevices();
        }
        catch (Exception ex)
        {
            Log.Warn($"Listing microphones failed: {ex.Message}");
            return [];
        }
    }

    private NpuSettings SelectedNpuSettings() => new()
    {
        ModelDir = _app.Config.Npu.ModelDir,
        ModelVariant = NpuModelStore.Variants[Math.Max(0, _npuVariant.SelectedIndex)].Id,
        ModelUrls = _app.Config.Npu.ModelUrls,
    };

    private void Save()
    {
        var boxes = new (HotkeyBox Box, string Name)[]
        {
            (_hkDictate, "Diktat"), (_hkOpen, "Offener Modus"), (_hkCancel, "Abbrechen"), (_hkPaste, "Letzten Text einfügen"),
            (_hkCycle, "Engine wechseln"), (_hkStyle, "Stil wechseln"), (_hkRewrite, "Auswahl umformulieren"), (_hkShow, "Fenster öffnen"),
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
        c.Hotkeys.CycleStyle = _hkStyle.Value;
        c.Hotkeys.RewriteSelection = _hkRewrite.Value;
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

        if (!string.IsNullOrWhiteSpace(_claudeKey.Text))
        {
            _app.Secrets.Set(EngineIds.Claude, _claudeKey.Text.Trim());
        }

        var styleIndex = Array.FindIndex(_styleRadios, r => r.Checked);
        c.PostProcess.Style = DictationStyles.All[Math.Max(0, styleIndex)];
        c.PostProcess.Provider = _ppProvider.SelectedIndex switch
        {
            1 => EngineIds.Gemini,
            2 => EngineIds.Claude,
            _ => EngineIds.OpenAi,
        };
        c.PostProcess.OpenAiModel = string.IsNullOrWhiteSpace(_ppOpenAiModel.Text) ? new PostProcessSettings().OpenAiModel : _ppOpenAiModel.Text.Trim();
        c.PostProcess.GeminiModel = string.IsNullOrWhiteSpace(_ppGeminiModel.Text) ? new PostProcessSettings().GeminiModel : _ppGeminiModel.Text.Trim();
        c.PostProcess.ClaudeModel = string.IsNullOrWhiteSpace(_ppClaudeModel.Text) ? new PostProcessSettings().ClaudeModel : _ppClaudeModel.Text.Trim();
        c.PostProcess.CustomPrompt = _ppCustom.Text.Trim();
        c.PostProcess.ResetToDefaultAfterUse = _ppResetAfterUse.Checked;
        c.PostProcess.DefaultStyle = DictationStyles.All[Math.Max(0, _ppDefaultStyle.SelectedIndex)];
        c.VoiceCommands.Enabled = _vcEnabled.Checked;
        c.VoiceCommands.SpokenPunctuation = _vcPunct.Checked;

        var variant = NpuModelStore.Variants[Math.Max(0, _npuVariant.SelectedIndex)].Id;
        var npuChanged = variant != c.Npu.ModelVariant || _npuShared.Checked != c.Npu.SharedMemory || (string?)_npuPerf.SelectedItem != c.Npu.PerformanceMode;
        c.Npu.ModelVariant = variant;
        c.Npu.PerformanceMode = (string?)_npuPerf.SelectedItem ?? "burst";
        c.Npu.Preload = _npuPreload.Checked;
        c.Npu.UseVocabularyPrompt = _npuPrompt.Checked;
        c.Npu.SharedMemory = _npuShared.Checked;
        c.Npu.LivePreview = _npuPreview.Checked;
        if (npuChanged)
        {
            TranscriberFactory.ReleaseNpu();
        }

        c.OpenMode.SilenceMs = (int)_openSilence.Value;
        c.OpenMode.MinSpeechMs = (int)_openMinSpeech.Value;
        c.OpenMode.MaxSegmentSeconds = (int)_openMaxSeg.Value;
        c.OpenMode.AutoStopMinutes = (int)_openAutoStop.Value;
        c.OpenMode.AddSpace = _openSpace.Checked;
        c.OpenMode.UseSileroVad = _openSilero.Checked;
        c.OpenMode.StopOnLock = _openLock.Checked;
        c.SilenceThreshold = (float)_silenceThreshold.Value;

        c.Microphone = _mic.SelectedIndex <= 0 ? string.Empty : (string)_mic.SelectedItem!;
        c.Insert.Mode = _insertMode.SelectedIndex switch
        {
            1 => InsertModes.Paste,
            2 => InsertModes.Type,
            _ => InsertModes.Auto,
        };
        c.Insert.TypeInApps = _typeApps.Text.Split(',', ';').Select(a => a.Trim().Replace(".exe", string.Empty, StringComparison.OrdinalIgnoreCase)).Where(a => a.Length > 0).ToList();
        c.Insert.TypedNewline = _typedNewline.SelectedIndex == 1 ? "enter" : "shift-enter";

        c.Ui.Overlay = _overlay.Checked;
        c.Ui.Sounds = _sounds.Checked;
        c.Ui.CheckUpdates = _updates.Checked;
        c.Ui.Theme = SelectedThemeId();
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
            _saveStatus.ForeColor = _app.HotkeyErrors.Count == 0 ? Theme.Success : Theme.Warning;
            _saveStatus.Text = _app.HotkeyErrors.Count == 0
                ? $"✓ Gespeichert um {DateTime.Now:HH:mm:ss}"
                : "Gespeichert, aber: " + string.Join(" ", _app.HotkeyErrors);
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

    private async Task TestMicrophoneAsync()
    {
        using var recorder = new WaveInRecorder { DeviceName = _mic.SelectedIndex <= 0 ? string.Empty : (string)_mic.SelectedItem! };
        try
        {
            recorder.Start();
            var until = DateTime.Now.AddSeconds(5);
            var peak = 0f;
            while (DateTime.Now < until && !IsDisposed)
            {
                var level = recorder.Level;
                peak = Math.Max(peak, level);
                _micLevel.Value = Math.Clamp((int)(level * 600), 0, 100);
                await Task.Delay(50);
            }

            recorder.Stop();
            _micLevel.Value = 0;
            _saveStatus.ForeColor = peak > 0.01f ? Theme.Success : Theme.Warning;
            _saveStatus.Text = peak > 0.01f
                ? $"✓ Mikrofon funktioniert (Spitzenpegel {peak:F3})."
                : "⚠ Sehr leise oder kein Signal – Mikrofon, Stummschaltung und Windows-Datenschutz prüfen.";
        }
        catch (Exception ex)
        {
            ShowSaveError("Mikrofontest fehlgeschlagen: " + ex.Message);
        }
    }

    private async Task DownloadAsync()
    {
        if (NpuModelStore.Variants[Math.Max(0, _npuVariant.SelectedIndex)].Id != NpuModelStore.GetVariant(_app.Config.Npu.ModelVariant).Id)
        {
            _npuProgress.Text = "Bitte zuerst speichern – dann wird die gewählte Variante geladen.";
            return;
        }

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
