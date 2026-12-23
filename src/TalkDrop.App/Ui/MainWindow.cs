using System.Diagnostics;
using System.Reflection;
using TalkDrop.App.Hotkeys;
using TalkDrop.Core;
using TalkDrop.Core.Audio;
using TalkDrop.Core.Config;
using TalkDrop.Core.Text;
using TalkDrop.Engines;
using TalkDrop.Engines.Npu;
using static TalkDrop.App.Ui.Dpi;

namespace TalkDrop.App.Ui;

/// <summary>
/// Main window: sidebar navigation, live status, hotkey editor, engines with API keys, dictation styles,
/// NPU model management, hands-free mode, general settings, history and info.
/// </summary>
internal sealed class MainWindow : Form
{
    private static readonly int CardWidth = Px(700);

    private static readonly (string Code, string Name)[] Languages =
    [
        ("de", "Deutsch"), ("en", "Englisch"), ("fr", "Französisch"), ("es", "Spanisch"), ("it", "Italienisch"), ("nl", "Niederländisch"),
        ("pl", "Polnisch"), ("pt", "Portugiesisch"), ("tr", "Türkisch"), ("cs", "Tschechisch"), ("da", "Dänisch"), ("sv", "Schwedisch"),
        ("hu", "Ungarisch"), ("ro", "Rumänisch"), ("hr", "Kroatisch"), ("ru", "Russisch"), ("uk", "Ukrainisch"), ("ar", "Arabisch"),
    ];

    private readonly IAppController _app;
    private readonly ScrollPanel _content = new() { Dock = DockStyle.Fill, Padding = Pad(28, 22, 28, 22) };
    private readonly Panel _saveBar = new() { Dock = DockStyle.Bottom, Height = Px(72), Padding = Pad(32, 14, 32, 10) };
    private readonly Label _saveStatus = Theme.MakeLabel(string.Empty, Theme.Small, Theme.Muted);
    private readonly List<(NavButton Button, string Key)> _nav = new();
    private readonly Dictionary<string, Func<Control>> _pages = new();
    private readonly HashSet<string> _settingsPages = ["hotkeys", "engines", "styles", "npu", "open", "general"];
    private readonly Dictionary<string, (Control Page, string Key)> _built = new();
    private string _current = "home";
    private string? _shownEngine;
    private string? _shownStyle;
    private IReadOnlyList<HistoryEntry>? _shownHistory;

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
    private readonly ComboBox _language = Theme.Combo(Languages.Select(l => l.Name).ToArray());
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
    private readonly Control?[] _modelRows = new Control?[3];
    private readonly TextBox _replacements = MultiLine(110);
    private readonly TextBox _appStyles = MultiLine(70);
    private readonly ComboBox _styleApp = Theme.Combo();
    private readonly ComboBox _styleForApp = Theme.Combo(DictationStyles.All.Select(DictationStyles.Label).ToArray());
    private readonly CheckBox _vcEnabled = Theme.Check("Sprachbefehle: „neue Zeile“, „neuer Absatz“, „Aufzählungspunkt“");
    private readonly CheckBox _vcPunct = Theme.Check("Gesprochene Satzzeichen umwandeln („Komma“, „Punkt“, „Fragezeichen“ …)");

    // ---- npu
    private readonly ComboBox _npuVariant = Theme.Combo(NpuModelStore.Variants.Select(v => $"{v.Label} ({v.Size})").ToArray());
    private readonly Label _npuVariantHint = Theme.MakeLabel(string.Empty, Theme.Small, Theme.Muted);
    private readonly ComboBox _npuPerf = Theme.Combo("burst", "sustained_high_performance", "high_performance", "balanced", "power_saver");
    private readonly CheckBox _npuPreload = Theme.Check("Modell beim Start laden (erstes Diktat ohne Wartezeit)");
    private readonly CheckBox _npuPrompt = Theme.Check("Vokabelliste mitgeben (bessere Schreibweise von Fachbegriffen)");
    private readonly CheckBox _npuShared = Theme.Check("Gemeinsamer Speicher für CPU und NPU (schneller; schaltet sich ab, wenn es nicht geht)");
    private readonly CheckBox _npuPreview = Theme.Check("Live-Vorschau des Textes während der Aufnahme");
    private readonly Label _npuStatus = Theme.MakeLabel(string.Empty, Theme.Body, Theme.Text, CardWidth - Px(60));
    private readonly Label _npuProgress = Theme.MakeLabel(string.Empty, Theme.Small, Theme.Muted);

    // ---- open mode
    private readonly NumericUpDown _openSilence = Theme.Number(300, 5000, 100);
    private readonly NumericUpDown _openMinSpeech = Theme.Number(100, 3000, 50);
    private readonly NumericUpDown _openMaxSeg = Theme.Number(5, 29, 1);
    private readonly NumericUpDown _openAutoStop = Theme.Number(0, 240, 1);
    private readonly NumericUpDown _silenceThreshold = Theme.Number(0.001m, 0.05m, 0.001m, 3);
    private readonly CheckBox _openSpace = Theme.Check("Leerzeichen zwischen aufeinanderfolgenden Sätzen einfügen");
    private readonly CheckBox _openSilero = Theme.Check("Sprache per KI erkennen – ignoriert Tastatur und Hintergrundgeräusche besser");
    private readonly CheckBox _openCalls = Theme.Check("Bei Anrufen pausieren (Teams, Zoom, Webex) – danach geht es von selbst weiter");
    private readonly CheckBox _openLock = Theme.Check("Beim Sperren von Windows automatisch beenden");

    // ---- general
    private readonly ComboBox _mic = Theme.Combo();
    private readonly ProgressBar _micLevel = new() { Width = Px(240), Height = Px(10), Maximum = 100, Style = ProgressBarStyle.Continuous, Margin = Pad(0, 14, 8, 4) };
    private readonly ComboBox _insertMode = Theme.Combo("Automatisch (Remote-Sitzungen tippen, sonst einfügen)", "Immer einfügen (Zwischenablage)", "Immer tippen (ohne Zwischenablage)");
    private readonly TextBox _typeApps = Theme.MakeTextBox(400);
    private readonly ComboBox _typedNewline = Theme.Combo("Umschalt+Enter (sicher in Chats)", "Enter");
    private readonly CheckBox _overlay = Theme.Check("Status-Anzeige unten am Bildschirm während Aufnahme/Transkription");
    private readonly CheckBox _sounds = Theme.Check("Kurze Töne bei Start/Stopp");
    private readonly CheckBox _autostart = Theme.Check("Mit Windows starten (nur für diesen Benutzer, ohne Admin)");

    // ---- info / updater
    private readonly Label _infoUpdateLabel = Theme.MakeLabel("Du nutzt die aktuelle Version.", Theme.Body, Theme.Muted, CardWidth - Px(60));
    private Button? _installUpdateBtn;
    private Button? _checkUpdateBtn;
    private readonly CheckBox _updates = Theme.Check("Beim Start auf neue Versionen prüfen (GitHub)");
    private readonly ComboBox _theme = Theme.Combo("Wie Windows", "Hell", "Dunkel", "Cyberpunk (Neon)", "Matrix (Terminal)", "Synthwave (Sunset)");
    private readonly NumericUpDown _historySize = Theme.Number(0, 200, 5);

    // ---- audio file
    private readonly Button _fileChoose = Theme.Primary("Datei auswählen …");
    private readonly Button _fileCancel = Theme.Secondary("Abbrechen");
    private readonly Label _fileStatus = Theme.MakeLabel(string.Empty, Theme.Body, Theme.Muted, CardWidth - Px(60));
    private readonly TextBox _fileText = MultiLine(330);
    private readonly Button _fileCopy = Theme.Secondary("Kopieren");
    private readonly Button _fileSave = Theme.Secondary("Als Textdatei speichern …");

    // ---- live
    private readonly StatusDot _homeDot = new();
    private readonly Label _homeState = Theme.MakeLabel(string.Empty, Theme.Big);
    private readonly Label _homeDetail = Theme.MakeLabel(string.Empty, Theme.Body, Theme.Muted, CardWidth - Px(60));
    private readonly Label _homeFailedText = Theme.MakeLabel(string.Empty, Theme.Body, Theme.Text, CardWidth - Px(60));
    private readonly Label _homeUpdateText = Theme.MakeLabel(string.Empty, Theme.Body, Theme.Text, CardWidth - Px(60));
    private Card? _homeFailed;
    private readonly ComboBox _homeEnginePicker = Theme.Combo("NPU (lokal)", "OpenAI (Cloud)", "Gemini (Cloud)");
    private readonly ComboBox _homeStylePicker = Theme.Combo(DictationStyles.All.Select(DictationStyles.Label).ToArray());
    private bool _syncingHomePickers;
    private readonly Button _homeDictate;
    private readonly Button _homeOpen;
    private readonly FlowLayoutPanel _homeHistory = new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true };
    private readonly ListView _historyList = new() { View = View.Details, FullRowSelect = true, Width = CardWidth - Px(44), Height = Px(380), Font = Theme.Body, BorderStyle = BorderStyle.None, HeaderStyle = ColumnHeaderStyle.Nonclickable };

    public MainWindow(IAppController app)
    {
        _app = app;
        Text = "TalkDrop";
        Icon = AppIcon.Window;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None; // sizes are already scaled, see Dpi
        ClientSize = Px(1020, 780);
        MinimumSize = Px(940, 640);

        // With a high scaling the window would otherwise be taller than a laptop screen.
        var screen = Screen.FromPoint(Cursor.Position).WorkingArea.Size;
        MinimumSize = new Size(Math.Min(MinimumSize.Width, screen.Width), Math.Min(MinimumSize.Height, screen.Height));
        Size = new Size(Math.Min(Width, screen.Width), Math.Min(Height, screen.Height));
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Body;

        _content.BackColor = Theme.Background;
        _saveBar.BackColor = Theme.Card;
        _homeHistory.BackColor = Theme.Card;
        _historyList.BackColor = Theme.Card;
        _historyList.ForeColor = Theme.Text;

        _homeDictate = Theme.Primary("🎙  Diktat starten", (_, _) => _app.ToggleDictation());
        _homeOpen = Theme.Secondary("👂  Offener Modus", (_, _) => _app.ToggleOpenMode());

        _fileText.ReadOnly = true;
        _fileChoose.Click += async (_, _) => await ChooseFileAsync();
        _fileCancel.Click += (_, _) => _app.CancelFile();
        _fileCopy.Click += (_, _) => CopyText(_app.FileText);
        _fileSave.Click += (_, _) => SaveFileText();
        _ppProvider.SelectedIndexChanged += (_, _) => ShowModelRow();
        _styleApp.DropDown += (_, _) => FillRunningApps();
        _insertMode.Width = _typeApps.Width;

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
            if (button.Selected != (k == key))
            {
                button.Selected = k == key;
            }
        }

        var page = PageFor(key, factory);
        _content.SuspendLayout();
        _content.AutoScrollPosition = Point.Empty;
        if (page.Parent != _content)
        {
            page.Location = new Point(_content.Padding.Left, _content.Padding.Top);
            _content.Controls.Add(page);
        }

        // Hide and show instead of removing: moving a page out and in again costs a tenth of a second.
        foreach (Control other in _content.Controls)
        {
            if (other != page)
            {
                other.Visible = false;
            }
        }

        page.Visible = true;
        _content.ResumeLayout(performLayout: true);
        _content.AutoScrollPosition = Point.Empty;
        _saveBar.Visible = _settingsPages.Contains(key);
        RefreshLive();
    }

    /// <summary>Pages are built once and kept, so switching is instant. Only outdated ones are built again.</summary>
    private Control PageFor(string name, Func<Control> build)
    {
        var key = PageKey(name);
        if (_built.TryGetValue(name, out var old) && old.Key == key)
        {
            return old.Page;
        }

        // The editors are fields and move over to the new page; the rest goes away with the old one.
        var page = build();
        _built[name] = (page, key);
        old.Page?.Dispose();
        return page;
    }

    /// <summary>Everything a page shows that is neither an editor nor updated in <see cref="RefreshLive"/>.</summary>
    private string PageKey(string name)
    {
        var c = _app.Config;
        return name switch
        {
            "home" => string.Join('|', c.Hotkey, c.Mode, c.Hotkeys.OpenMode, c.Hotkeys.PasteLast, c.Hotkeys.RewriteSelection,
                c.Hotkeys.CycleEngine, c.Hotkeys.CycleStyle, _app.UpdateInfo is null, _app.UpdateAvailable),
            "hotkeys" => string.Join('|', _app.HotkeyErrors),
            _ => string.Empty,
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var (page, _) in _built.Values)
            {
                page.Dispose();
            }

            _built.Clear();
        }

        base.Dispose(disposing);
    }

    // ---------------------------------------------------------------- chrome

    private static RadioButton Radio(string text, bool bold = false) => new()
    {
        Text = text,
        AutoSize = true,
        Font = bold ? Theme.BodyBold : Theme.Body,
        ForeColor = Theme.Text,
        Margin = Pad(0, 5, 0, 5),
        UseMnemonic = false,
    };

    private static TextBox MultiLine(int height) => new()
    {
        Multiline = true,
        Width = CardWidth - Px(48),
        Height = Px(height),
        ScrollBars = ScrollBars.Vertical,
        Font = Theme.Body,
        BorderStyle = BorderStyle.FixedSingle,
        AcceptsReturn = true,
        BackColor = Theme.Input,
        ForeColor = Theme.Text,
    };

    private void BuildChrome()
    {
        var sidebar = new Panel { Dock = DockStyle.Left, Width = Px(220), TabIndex = 0, BackColor = Theme.Sidebar };
        var brand = new Panel { Dock = DockStyle.Top, Height = Px(92), BackColor = Theme.Sidebar };
        brand.Paint += (_, e) =>
        {
            Theme.DrawLogo(e.Graphics, new RectangleF(Px(22), Px(24), Px(40), Px(46)), Color.FromArgb(96, 165, 250), Theme.Violet, Color.White);
            using var title = new Font("Segoe UI Semibold", 15f * FontFactor);
            using var sub = new Font("Segoe UI", 8.5f * FontFactor);
            e.Graphics.DrawString("TalkDrop", title, Brushes.White, Px(70), Px(26));
            using var muted = new SolidBrush(Theme.SidebarText);
            e.Graphics.DrawString("Sprechen. Loslassen. Fertig.", sub, muted, Px(72), Px(54));
        };

        var items = new (string Key, string Icon, string Text)[]
        {
            ("home", "🏠", "Übersicht"),
            ("hotkeys", "⌨", "Hotkeys"),
            ("engines", "☁", "Engines & API-Keys"),
            ("styles", "✍", "Stile & Befehle"),
            ("npu", "⚡", "NPU (Snapdragon)"),
            ("open", "👂", "Offener Modus"),
            ("file", "🎵", "Audiodatei"),
            ("general", "⚙", "Allgemein"),
            ("history", "🕘", "Verlauf"),
            ("info", "ℹ", "Info"),
        };

        // Dock=Top stacks in reverse order of adding.
        foreach (var (key, icon, text) in Enumerable.Reverse(items))
        {
            var button = new NavButton(icon, text) { TabIndex = Array.FindIndex(items, x => x.Key == key) };
            button.Click += (_, _) => Navigate(key);
            sidebar.Controls.Add(button);
            _nav.Add((button, key));
        }

        sidebar.Controls.Add(brand);

        var version = Theme.MakeLabel("v" + AppVersion, Theme.Small, Theme.SidebarText);
        version.Dock = DockStyle.Bottom;
        version.Padding = Pad(22, 0, 0, 14);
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
        sub.Margin = Pad(0, 0, 0, 18);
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
        _pages["file"] = BuildFile;
        _pages["general"] = BuildGeneral;
        _pages["history"] = BuildHistory;
        _pages["info"] = BuildInfo;
    }

    // ---------------------------------------------------------------- pages

    private Control BuildHome()
    {
        var root = PageRoot("Übersicht", "Alles läuft im Hintergrund. Diktieren geht in jedem Programm per Hotkey.");

        var status = new Card(CardWidth);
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
        actions.Margin = Pad(0, 10, 0, 0);
        status.Add(actions);
        root.Controls.Add(status);

        _homeFailed = new Card(CardWidth, "Nicht erkannte Aufnahmen");
        _homeFailed.Add(_homeFailedText);
        _homeFailed.Add(ButtonRow(
            Theme.Primary("Erneut senden", async (_, _) => await _app.RetryFailedAsync()),
            Theme.Secondary("Verwerfen", (_, _) => _app.DiscardFailed())));
        root.Controls.Add(_homeFailed);

        if (_app.UpdateInfo is not null)
        {
            var card = new Card(CardWidth, "Update");
            card.Add(_homeUpdateText);
            card.Add(_app.UpdateAvailable
                ? Theme.Primary("Jetzt aktualisieren", async (_, _) => await _app.InstallUpdateAsync())
                : Theme.Secondary("Zur Download-Seite", (_, _) => OpenUrl(_app.UpdateUrl ?? "https://github.com/Strugglechen1337/TalkDrop/releases")));
            root.Controls.Add(card);
        }

        var recent = new Card(CardWidth, "Zuletzt diktiert", "Anklicken kopiert den Text. Er liegt nur im Arbeitsspeicher, nie auf der Festplatte.");
        recent.Add(_homeHistory);
        root.Controls.Add(recent);

        var keys = new Card(CardWidth, "Wichtige Hotkeys", "Funktionieren in jedem Programm.");
        AddHotkeyLine(keys, "Diktat", _app.Config.Hotkey, _app.Config.Mode == RecordingModes.Toggle ? "drücken = Start/Stopp" : "halten und sprechen");
        AddHotkeyLine(keys, "Offener Modus", _app.Config.Hotkeys.OpenMode, "hört dauerhaft zu");
        AddHotkeyLine(keys, "Letzten Text einfügen", _app.Config.Hotkeys.PasteLast, string.Empty);
        AddHotkeyLine(keys, "Text umformulieren", _app.Config.Hotkeys.RewriteSelection, "vorher Text markieren");
        keys.Add(Theme.Secondary("Alle Hotkeys", (_, _) => Navigate("hotkeys")));
        root.Controls.Add(keys);
        return root;
    }

    private static void AddHotkeyLine(Card card, string caption, string combo, string hint)
    {
        var text = HotkeyDefinition.TryParse(combo, out var hk, out _) ? hk.ToDisplayString() : "– aus –";
        var chip = Theme.MakeLabel(text, Theme.BodyBold, Theme.Accent);
        chip.AutoSize = false;
        chip.Size = Px(210, 28);
        chip.TextAlign = ContentAlignment.MiddleLeft;
        card.Row(caption, chip, Hint(hint));
    }

    private Control BuildHotkeys()
    {
        var root = PageRoot("Hotkeys", "In ein Feld klicken und die gewünschte Kombination drücken. Rücktaste/Entf = deaktivieren.");

        var dictate = new Card(CardWidth, "Diktat", "Der wichtigste Hotkey. Der Text wird dort eingefügt, wo der Cursor steht.");
        dictate.Row("Tastenkombination", _hkDictate);
        dictate.Add(_modePtt);
        dictate.Add(_modeToggle);
        root.Controls.Add(dictate);

        var more = new Card(CardWidth, "Weitere Aktionen");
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
            var errors = new Card(CardWidth, "Konflikte");
            foreach (var error in _app.HotkeyErrors)
            {
                errors.Add(Theme.MakeLabel("⚠ " + error, Theme.Body, Theme.Danger, CardWidth - Px(60)));
            }

            root.Controls.Add(errors);
        }

        return root;
    }

    private Control BuildEngines()
    {
        var root = PageRoot("Engines & API-Keys", "Wähle, wo gesprochen in Text umgewandelt wird. Keys werden mit Windows-DPAPI verschlüsselt gespeichert.");

        var choose = new Card(CardWidth, "Aktive Engine", "Wechsel jederzeit auch per Hotkey oder Tray-Menü.");
        choose.Add(_engNpu);
        choose.Add(_engOpenAi);
        choose.Add(_engGemini);
        choose.Row("Gesprochene Sprache", _language);
        root.Controls.Add(choose);

        var openAi = new Card(CardWidth, "OpenAI", "Transkription über /v1/audio/transcriptions. Key unter platform.openai.com.");
        openAi.Row("Modell", _openAiModel);
        openAi.Row("API-Key", _openAiKey, Theme.Secondary("Testen", async (_, _) => await TestKeyAsync(EngineIds.OpenAi, _openAiKey, _openAiTest)));
        openAi.Add(_openAiTest);
        root.Controls.Add(openAi);

        var gemini = new Card(CardWidth, "Google Gemini", "generateContent mit Audio. Key unter aistudio.google.com.");
        gemini.Row("Modell", _geminiModel);
        gemini.Row("API-Key", _geminiKey, Theme.Secondary("Testen", async (_, _) => await TestKeyAsync(EngineIds.Gemini, _geminiKey, _geminiTest)));
        gemini.Add(_geminiTest);
        root.Controls.Add(gemini);

        var claude = new Card(CardWidth, "Anthropic Claude (nur für Diktat-Stile)", "Kein Audio-Upload – nur für Stile wie „Korrigiert“, „E-Mail“ oder „Ticket“ in Kombination mit NPU/Cloud. Key unter console.anthropic.com.");
        claude.Row("API-Key", _claudeKey, Theme.Secondary("Testen", async (_, _) => await TestKeyAsync(EngineIds.Claude, _claudeKey, _claudeTest)));
        claude.Add(_claudeTest);
        root.Controls.Add(claude);

        var vocab = new Card(CardWidth, "Vokabular", "Ein Begriff pro Zeile. Hilft allen Engines bei der Schreibweise von Fachbegriffen.");
        vocab.Add(_vocabulary);
        root.Controls.Add(vocab);
        return root;
    }

    private Control BuildStyles()
    {
        var root = PageRoot("Stile & Befehle", "Ein Stil korrigiert oder formt das Diktat per KI um – von „Korrigiert“ (nur Fehler und Füllwörter) bis zum Ticket-Eintrag. Wechsel per Hotkey – das Overlay zeigt den aktiven Stil.");

        var styles = new Card(CardWidth, "Aktiver Stil", "„Normal“ fügt den erkannten Text direkt ein. Alle anderen Stile senden den Text (nicht das Audio) an das gewählte Sprachmodell.");
        foreach (var radio in _styleRadios)
        {
            styles.Add(radio);
        }

        styles.Add(Theme.MakeLabel("Eigener Prompt", Theme.BodyBold, Theme.Text));
        styles.Add(_ppCustom);
        styles.Add(_ppResetAfterUse);
        styles.Row("Standard-Stil", _ppDefaultStyle, Hint("zu diesem Stil wird zurückgewechselt"));
        root.Controls.Add(styles);

        var provider = new Card(CardWidth, "Sprachmodell für Stile", "Nutzt den API-Key des jeweiligen Anbieters (Seite „Engines & API-Keys“).");
        provider.Row("Anbieter", _ppProvider);
        _modelRows[0] = provider.Row("Modell", _ppOpenAiModel);
        _modelRows[1] = provider.Row("Modell", _ppGeminiModel);
        _modelRows[2] = provider.Row("Modell", _ppClaudeModel);
        ShowModelRow();
        root.Controls.Add(provider);

        var apps = new Card(CardWidth, "Stil je Programm", "In diesen Programmen gilt automatisch ein eigener Stil, z. B. E-Mail in Outlook. Wechselst du den Stil von Hand, geht deine Wahl beim nächsten Diktat vor.");
        apps.Row("Programm", _styleApp);
        _styleForApp.SelectedIndex = Math.Max(0, _styleForApp.SelectedIndex);
        apps.Row("Stil", _styleForApp, Theme.Secondary("Hinzufügen", (_, _) => AddAppStyle()));
        apps.Add(_appStyles);
        root.Controls.Add(apps);

        var replace = new Card(CardWidth, "Ersetzungen & Textbausteine", "Eine Zeile pro Eintrag: gesprochen = geschrieben. Für eine neue Zeile \\n schreiben. Wird lokal umgesetzt, in allen Engines.");
        replace.Add(_replacements);
        replace.Add(Theme.MakeLabel("Beispiele:\nNetz Skaler = NetScaler\nBaustein Gruß = Viele Grüße\\nMax Mustermann", Theme.Small, Theme.Muted, CardWidth - Px(60)));
        root.Controls.Add(replace);

        var commands = new Card(CardWidth, "Sprachbefehle", "Werden lokal umgesetzt, auch ohne Stil.");
        commands.Add(_vcEnabled);
        commands.Add(_vcPunct);
        commands.Add(Theme.MakeLabel("Beispiel: „Hallo Team neuer Absatz der Server läuft wieder“ →\nHallo Team\n\nDer Server läuft wieder", Theme.Small, Theme.Muted, CardWidth - Px(60)));
        root.Controls.Add(commands);
        return root;
    }

    private void ShowModelRow()
    {
        for (var i = 0; i < _modelRows.Length; i++)
        {
            if (_modelRows[i] is { } row)
            {
                row.Visible = i == Math.Max(0, _ppProvider.SelectedIndex);
            }
        }
    }

    /// <summary>Offers the programs that have a window right now, so nobody has to know process names.</summary>
    private void FillRunningApps()
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.Id != Environment.ProcessId && process.MainWindowHandle != IntPtr.Zero)
                    {
                        names.Add(process.ProcessName);
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // ended in the meantime or not ours
                }
            }
        }

        var selected = _styleApp.SelectedItem as string;
        _styleApp.Items.Clear();
        _styleApp.Items.AddRange([.. names]);
        _styleApp.SelectedItem = selected;
    }

    private void AddAppStyle()
    {
        if (_styleApp.SelectedItem is not string app)
        {
            ShowSaveError("Bitte zuerst ein laufendes Programm auswählen.");
            return;
        }

        var others = EntryLines(_appStyles).Where(l => !(AppStyles.TryParse(l, out var name, out _) && string.Equals(name, app, StringComparison.OrdinalIgnoreCase)));
        _appStyles.Lines = [.. others, AppStyles.Format(app, DictationStyles.All[Math.Max(0, _styleForApp.SelectedIndex)])];
        _saveStatus.ForeColor = Theme.Muted;
        _saveStatus.Text = "Noch nicht gespeichert.";
    }

    private static List<string> EntryLines(TextBox box) => box.Lines.Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

    private Control BuildNpu()
    {
        var root = PageRoot("NPU (Snapdragon)", "Whisper läuft lokal auf der Hexagon-NPU. Keine Cloud, kein Datenabfluss. Die Modelle sind für den Snapdragon X2 Elite gebaut.");

        var status = new Card(CardWidth, "Modell");
        _npuVariant.Width = Px(300);
        _npuVariant.SelectedIndexChanged -= OnNpuVariantChanged;
        _npuVariant.SelectedIndexChanged += OnNpuVariantChanged;
        _npuVariantHint.Margin = Pad(0, 9, 0, 0);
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
        status.Add(Theme.MakeLabel("Erst Variante wählen und speichern, dann herunterladen. Kein Internetzugriff auf Qualcomm? ZIP im Browser laden und in den Modellordner legen – TalkDrop entpackt es selbst.", Theme.Small, Theme.Muted, CardWidth - Px(60)));
        root.Controls.Add(status);

        var perf = new Card(CardWidth, "Verhalten");
        perf.Add(_npuPreview);
        perf.Add(_npuPrompt);
        perf.Add(_npuPreload);
        root.Controls.Add(perf);

        var advanced = new Card(CardWidth);
        advanced.Row("Performance-Modus", _npuPerf);
        advanced.Add(_npuShared);
        root.Controls.Add(advanced.Collapse("Erweitert"));
        return root;
    }

    private Control BuildOpenMode()
    {
        var root = PageRoot("Offener Modus", "Einmal per Hotkey starten – TalkDrop hört zu und fügt nach jeder Sprechpause den Text ein. Nochmal drücken oder Esc beendet.");

        var card = new Card(CardWidth, "Zuhören");
        card.Row("Pause bis Einfügen", _openSilence, Hint("Millisekunden (1000 = 1 Sekunde)"));
        card.Row("Automatisch beenden", _openAutoStop, Hint("Minuten ohne Sprache (0 = nie)"));
        card.Add(_openCalls);
        card.Add(_openLock);
        card.Add(_openSpace);
        root.Controls.Add(card);

        var advanced = new Card(CardWidth);
        advanced.Add(_openSilero);
        advanced.Row("Mindest-Sprechdauer", _openMinSpeech, Hint("Millisekunden – kürzere Geräusche werden ignoriert"));
        advanced.Row("Längster Satz", _openMaxSeg, Hint("Sekunden – danach wird auch ohne Pause eingefügt"));
        advanced.Row("Stille-Schwelle", _silenceThreshold, Hint("Lautstärke – höher bei lauter Umgebung, gilt auch fürs Diktat"));
        root.Controls.Add(advanced.Collapse("Erweitert"));
        return root;
    }

    private Control BuildGeneral()
    {
        var root = PageRoot("Allgemein", "Mikrofon, Einfügen, Darstellung und Datenschutz.");

        var mic = new Card(CardWidth, "Mikrofon");
        mic.Row("Gerät", _mic, Theme.Secondary("Testen", async (_, _) => await TestMicrophoneAsync()));
        mic.Row("Pegel", _micLevel);
        root.Controls.Add(mic);

        var insert = new Card(CardWidth, "Einfügen", "In Citrix-, RDP- oder VDI-Sitzungen ohne Zwischenablage-Umleitung tippt TalkDrop den Text Zeichen für Zeichen.");
        insert.Row("Methode", _insertMode);
        insert.Row("Tippen in Apps", _typeApps);
        insert.Add(Hint("Prozessnamen ohne .exe, kommagetrennt (z. B. wfica32, mstsc, msrdc)"));
        insert.Row("Zeilenumbruch beim Tippen", _typedNewline);
        root.Controls.Add(insert);

        var card = new Card(CardWidth, "Verhalten & Darstellung");
        card.Row("Design", _theme, Theme.Secondary("Overlay testen", (_, _) => _app.PreviewOverlay(SelectedThemeId())));
        card.Add(_overlay);
        card.Add(_sounds);
        card.Add(_autostart);
        card.Add(_updates);
        card.Row("Verlauf (Einträge)", _historySize, Hint("nur im Arbeitsspeicher, 0 = aus"));
        root.Controls.Add(card);

        var paths = new Card(CardWidth, "Speicherorte & Backup", "Export enthält alle Einstellungen, Hotkeys, Stile und dein Vokabular – niemals deine API-Keys.");
        paths.Add(Theme.MakeLabel(AppPaths.BaseDir + (AppPaths.IsPortable ? "  (Portable-Modus)" : string.Empty), Theme.Mono, Theme.Text, CardWidth - Px(60)));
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
        var card = new Card(CardWidth);

        _historyList.Columns.Clear();
        _historyList.Columns.Add("Zeit", Px(68));
        _historyList.Columns.Add("Engine / Stil", Px(130));
        _historyList.Columns.Add("Dauer", Px(62));
        _historyList.Columns.Add("Text");
        FitHistoryText();
        _historyList.OwnerDraw = true; // the system header stays white in the dark designs
        _historyList.DrawColumnHeader -= OnDrawHistoryHeader;
        _historyList.DrawColumnHeader += OnDrawHistoryHeader;
        _historyList.DrawItem -= OnDrawHistoryItem;
        _historyList.DrawItem += OnDrawHistoryItem;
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

    private void OnDrawHistoryItem(object? sender, DrawListViewItemEventArgs e) => e.DrawDefault = true;

    private void OnDrawHistoryHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
    {
        using var back = new SolidBrush(Theme.Background);
        e.Graphics.FillRectangle(back, e.Bounds);
        TextRenderer.DrawText(e.Graphics, e.Header?.Text, Theme.Small, Rectangle.Inflate(e.Bounds, -Px(6), 0), Theme.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private Control BuildFile()
    {
        var root = PageRoot("Audiodatei", "Sprachmemos, Mitschnitte oder Videos in Text umwandeln: MP3, M4A, WAV, WMA oder MP4.");
        var card = new Card(CardWidth);
        card.Add(ButtonRow(_fileChoose, _fileCancel));
        card.Add(_fileStatus);
        card.Add(_fileText);
        card.Add(ButtonRow(_fileCopy, _fileSave));
        root.Controls.Add(card);
        return root;
    }

    private void RefreshFilePage()
    {
        var cloud = _app.Config.Engine != EngineIds.Npu;
        _fileChoose.Enabled = !_app.FileBusy;
        _fileCancel.Visible = _app.FileBusy;
        _fileStatus.Text = _app.FileStatus.Length > 0
            ? _app.FileStatus
            : cloud
                ? $"Aktive Engine: {TrayApplicationContext.EngineLabel(_app.Config.Engine)}. Der Ton der Datei wird dorthin hochgeladen."
                : "Aktive Engine: NPU. Die Datei bleibt auf deinem Gerät.";
        if (_fileText.Text != _app.FileText.ReplaceLineEndings())
        {
            _fileText.Text = _app.FileText.ReplaceLineEndings();
        }

        _fileCopy.Enabled = _fileSave.Enabled = _app.FileText.Length > 0;
    }

    private async Task ChooseFileAsync()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Audiodatei auswählen",
            Filter = "Audio und Video|*.mp3;*.m4a;*.wav;*.wma;*.aac;*.flac;*.mp4;*.mov;*.wmv|Alle Dateien|*.*",
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            await _app.TranscribeFileAsync(dialog.FileName);
        }
    }

    private void SaveFileText()
    {
        using var dialog = new SaveFileDialog { Title = "Text speichern", Filter = "Textdatei|*.txt", FileName = "Transkript.txt" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, _app.FileText);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Speichern fehlgeschlagen: " + ex.Message, "TalkDrop", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private Control BuildInfo()
    {
        var root = PageRoot("Info", "Open Source unter MIT-Lizenz. Beiträge willkommen!");
        var card = new Card(CardWidth, "TalkDrop " + AppVersion);
        _infoUpdateLabel.Text = _app.UpdateInfo ?? "Du nutzt die aktuelle Version.";
        card.Add(_infoUpdateLabel);
        card.Add(Theme.MakeLabel("Portable Diktier-App für Windows. Whisper lokal auf der Snapdragon-NPU oder per OpenAI/Gemini – ohne Admin-Rechte.", Theme.Body, Theme.Text, CardWidth - Px(60)));
        card.Add(Theme.MakeLabel($"Laufzeit: .NET {Environment.Version} · {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture} · {Environment.OSVersion.VersionString}", Theme.Small, Theme.Muted, CardWidth - Px(60)));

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

        var credits = new Card(CardWidth, "Danksagungen");
        credits.Add(Theme.MakeLabel("OpenAI Whisper (MIT) · Silero VAD (MIT) · ONNX Runtime + QNN Execution Provider (MIT) · Qualcomm AI Hub Models", Theme.Small, Theme.Muted, CardWidth - Px(60)));
        root.Controls.Add(credits);
        return root;
    }

    private static Label Hint(string text)
    {
        var label = Theme.MakeLabel(text, Theme.Small, Theme.Muted);
        label.Margin = Pad(0, 0, 0, 0);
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
        if (_built.TryGetValue(_current, out var shown) && shown.Key != PageKey(_current))
        {
            Navigate(_current); // comes back here
            return;
        }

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

        // Only follow changes from outside (hotkey, tray): otherwise a choice that is not saved yet would jump back.
        if (_shownEngine != _app.Config.Engine)
        {
            _shownEngine = _app.Config.Engine;
            _engNpu.Checked = engineIdx == 0;
            _engOpenAi.Checked = engineIdx == 1;
            _engGemini.Checked = engineIdx == 2;
        }

        if (_shownStyle != _app.Config.PostProcess.Style)
        {
            _shownStyle = _app.Config.PostProcess.Style;
            for (var i = 0; i < _styleRadios.Length; i++)
            {
                _styleRadios[i].Checked = i == styleIdx;
            }
        }

        if (_homeFailed is not null)
        {
            _homeFailed.Visible = _app.FailedCount > 0;
        }

        _homeFailedText.Text = (_app.FailedCount == 1 ? "Eine Aufnahme wartet" : $"{_app.FailedCount} Aufnahmen warten")
            + $" noch, bis du TalkDrop beendest. Nach dem erneuten Senden fügt {DisplayHotkey(_app.Config.Hotkeys.PasteLast)} den Text ein.";
        _homeUpdateText.Text = _app.UpdateInfo ?? string.Empty;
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

        RefreshFilePage();
        if (_shownHistory is null || !_shownHistory.SequenceEqual(_app.History, ReferenceEqualityComparer.Instance))
        {
            _shownHistory = [.. _app.History];
            ShowHistory();
        }
    }

    private void ShowHistory()
    {
        _homeHistory.SuspendLayout();
        var outdated = _homeHistory.Controls.Cast<Control>().ToArray();
        _homeHistory.Controls.Clear();
        foreach (var control in outdated)
        {
            control.Dispose();
        }

        if (_app.History.Count == 0)
        {
            _homeHistory.Controls.Add(Theme.MakeLabel("Noch nichts diktiert. Probier’s aus: " + DisplayHotkey(_app.Config.Hotkey), Theme.Body, Theme.Muted, CardWidth - Px(60)));
        }

        foreach (var entry in _app.History.Take(4))
        {
            var text = entry.Text.ReplaceLineEndings(" ");
            var label = Theme.MakeLabel($"{entry.Time:HH:mm}  ·  {(text.Length > 180 ? text[..180] + " …" : text)}", Theme.Body, Theme.Text, CardWidth - Px(60));
            label.Cursor = Cursors.Hand;
            label.Click += async (_, _) =>
            {
                if (!CopyText(entry.Text))
                {
                    return;
                }

                var (shown, color) = (label.Text, label.ForeColor);
                (label.Text, label.ForeColor) = ("✓ Kopiert", Theme.Success);
                await Task.Delay(900);
                if (!label.IsDisposed)
                {
                    (label.Text, label.ForeColor) = (shown, color);
                }
            };
            _homeHistory.Controls.Add(label);
        }

        _homeHistory.ResumeLayout();

        _historyList.BeginUpdate();
        _historyList.Items.Clear();
        foreach (var entry in _app.History)
        {
            _historyList.Items.Add(new ListViewItem(new[] { entry.Time.ToString("HH:mm:ss"), entry.Engine, $"{entry.ProcessingSeconds:F1} s", entry.Text }) { Tag = entry });
        }

        _historyList.EndUpdate();
        FitHistoryText();
    }

    /// <summary>The text column fills the rest: Windows paints a gap next to the header white, even in the dark designs.</summary>
    private void FitHistoryText()
    {
        if (_historyList.Columns.Count == 4)
        {
            _historyList.Columns[3].Width = _historyList.ClientSize.Width - Px(68) - Px(130) - Px(62);
        }
    }

    /// <summary>False if another program blocks the clipboard.</summary>
    private static bool CopyText(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or ArgumentNullException)
        {
            Log.Warn($"Copy failed: {ex.Message}");
            return false;
        }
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
            CopyText(entry.Text);
        }
    }

    private void OnHistoryCopyRaw(object? sender, EventArgs e)
    {
        if (_historyList.SelectedItems.Count > 0 && _historyList.SelectedItems[0].Tag is HistoryEntry entry)
        {
            CopyText(entry.RawText ?? entry.Text);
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
        _shownEngine = c.Engine;
        _shownStyle = c.PostProcess.Style;
        var language = Array.FindIndex(Languages, l => string.Equals(l.Code, c.Language, StringComparison.OrdinalIgnoreCase));
        if (language < 0)
        {
            // Set by hand in config.json: keep it selectable.
            language = _language.FindStringExact(c.Language);
            language = language >= 0 ? language : _language.Items.Add(c.Language);
        }

        _language.SelectedIndex = language;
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
        _replacements.Lines = [.. c.Replacements];
        _appStyles.Lines = [.. c.PostProcess.AppStyles];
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
        _openCalls.Checked = c.OpenMode.PauseInCalls;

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

        var appStyles = EntryLines(_appStyles);
        if (appStyles.Find(l => !AppStyles.TryParse(l, out _, out _)) is { } unknown)
        {
            ShowSaveError($"Stil je Programm: „{unknown}“ ist unklar. Richtig wäre z. B.: outlook = E-Mail");
            return;
        }

        var replacements = EntryLines(_replacements);
        if (replacements.Find(l => Replacements.Parse([l]).Count == 0) is { } incomplete)
        {
            ShowSaveError($"Ersetzungen: In „{incomplete}“ fehlt das Gleichheitszeichen oder das gesprochene Wort.");
            return;
        }

        try
        {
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
        }
        catch (Exception ex)
        {
            Log.Error("Saving API keys failed", ex);
            ShowSaveError("API-Key konnte nicht gespeichert werden: " + ex.Message);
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
        c.Language = _language.SelectedIndex < Languages.Length ? Languages[Math.Max(0, _language.SelectedIndex)].Code : (string)_language.SelectedItem!;
        c.OpenAi.Model = string.IsNullOrWhiteSpace(_openAiModel.Text) ? new OpenAiSettings().Model : _openAiModel.Text.Trim();
        c.Gemini.Model = string.IsNullOrWhiteSpace(_geminiModel.Text) ? new GeminiSettings().Model : _geminiModel.Text.Trim();
        c.Vocabulary = _vocabulary.Lines.Select(l => l.Trim()).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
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
        c.Replacements = replacements;
        c.PostProcess.AppStyles = appStyles;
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
        c.OpenMode.PauseInCalls = _openCalls.Checked;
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
