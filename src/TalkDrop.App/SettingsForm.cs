using TalkDrop.App.Hotkeys;
using TalkDrop.Core;
using TalkDrop.Core.Config;
using TalkDrop.Core.Security;

namespace TalkDrop.App;

/// <summary>Settings dialog built in code (no designer files).</summary>
internal sealed class SettingsForm : Form
{
    private const string KeyPlaceholder = "(gespeichert – leer lassen zum Beibehalten)";

    private readonly AppConfig _config;
    private readonly SecretStore _secrets;

    private readonly ComboBox _engine = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox _mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly TextBox _hotkey = new() { Width = 260 };
    private readonly TextBox _language = new() { Width = 80 };
    private readonly TextBox _openAiModel = new() { Width = 260 };
    private readonly TextBox _openAiKey = new() { Width = 360, UseSystemPasswordChar = true };
    private readonly TextBox _geminiModel = new() { Width = 260 };
    private readonly TextBox _geminiKey = new() { Width = 360, UseSystemPasswordChar = true };
    private readonly TextBox _vocabulary = new() { Width = 360, Height = 110, Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true };

    public SettingsForm(AppConfig config, SecretStore secrets)
    {
        _config = config;
        _secrets = secrets;

        Text = "TalkDrop – Einstellungen";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);
        Icon = TrayIcons.For(TrayState.Ready);
        TopMost = true;

        _engine.Items.AddRange([EngineIds.Npu, EngineIds.OpenAi, EngineIds.Gemini]);
        _mode.Items.AddRange([RecordingModes.PushToTalk, RecordingModes.Toggle]);

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        AddRow(grid, "Engine", _engine);
        AddRow(grid, "Modus", _mode);
        AddRow(grid, "Hotkey", _hotkey);
        AddRow(grid, "", Hint("z. B. Ctrl+Alt+Space, Ctrl+Shift+D, F9"));
        AddRow(grid, "Sprache", _language);
        AddRow(grid, "OpenAI-Modell", _openAiModel);
        AddRow(grid, "OpenAI-API-Key", _openAiKey);
        AddRow(grid, "Gemini-Modell", _geminiModel);
        AddRow(grid, "Gemini-API-Key", _geminiKey);
        AddRow(grid, "Vokabular", _vocabulary);
        AddRow(grid, "", Hint("ein Begriff pro Zeile"));
        AddRow(grid, "Ablage", Hint(AppPaths.BaseDir + (AppPaths.IsPortable ? "  (Portable-Modus)" : string.Empty)));
        AddRow(grid, "", Hint("npu = lokal auf dem Snapdragon (Audio bleibt auf dem Gerät). openai/gemini senden Audio in die Cloud."));

        var save = new Button { Text = "Speichern", DialogResult = DialogResult.None, AutoSize = true };
        var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, AutoSize = true };
        save.Click += (_, _) => OnSave();
        AcceptButton = save;
        CancelButton = cancel;

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(save);
        grid.Controls.Add(buttons, 1, grid.RowCount);
        grid.RowCount++;

        Controls.Add(grid);
        LoadValues();
    }

    private void LoadValues()
    {
        _engine.SelectedItem = _engine.Items.Contains(_config.Engine) ? _config.Engine : EngineIds.OpenAi;
        _mode.SelectedItem = _mode.Items.Contains(_config.Mode) ? _config.Mode : RecordingModes.PushToTalk;
        _hotkey.Text = _config.Hotkey;
        _language.Text = _config.Language;
        _openAiModel.Text = _config.OpenAi.Model;
        _geminiModel.Text = _config.Gemini.Model;
        _openAiKey.PlaceholderText = _secrets.Has(EngineIds.OpenAi) ? KeyPlaceholder : "sk-…";
        _geminiKey.PlaceholderText = _secrets.Has(EngineIds.Gemini) ? KeyPlaceholder : "AIza…";
        _vocabulary.Text = string.Join(Environment.NewLine, _config.Vocabulary);
    }

    private void OnSave()
    {
        if (!HotkeyDefinition.TryParse(_hotkey.Text, out var hotkey, out var error))
        {
            MessageBox.Show(this, error, "Hotkey ungültig", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _hotkey.Focus();
            return;
        }

        _config.Engine = (string?)_engine.SelectedItem ?? EngineIds.OpenAi;
        _config.Mode = (string?)_mode.SelectedItem ?? RecordingModes.PushToTalk;
        _config.Hotkey = hotkey.ToString();
        _config.Language = string.IsNullOrWhiteSpace(_language.Text) ? "de" : _language.Text.Trim().ToLowerInvariant();
        _config.OpenAi.Model = _openAiModel.Text.Trim();
        _config.Gemini.Model = _geminiModel.Text.Trim();
        _config.Vocabulary = _vocabulary.Lines
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (!string.IsNullOrWhiteSpace(_openAiKey.Text))
        {
            _secrets.Set(EngineIds.OpenAi, _openAiKey.Text.Trim());
        }

        if (!string.IsNullOrWhiteSpace(_geminiKey.Text))
        {
            _secrets.Set(EngineIds.Gemini, _geminiKey.Text.Trim());
        }

        ConfigStore.Save(_config);
        DialogResult = DialogResult.OK;
        Close();
    }

    private static void AddRow(TableLayoutPanel grid, string label, Control control)
    {
        var row = grid.RowCount;
        grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 8, 0) }, 0, row);
        grid.Controls.Add(control, 1, row);
        grid.RowCount++;
    }

    private static Label Hint(string text) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(380, 0),
        ForeColor = SystemColors.GrayText,
    };
}
