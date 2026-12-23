using System.ComponentModel;
using System.Runtime.InteropServices;
using TalkDrop.App.Hotkeys;
using static TalkDrop.App.Ui.Dpi;

namespace TalkDrop.App.Ui;

/// <summary>
/// Vertical-only scrollable container that never jumps to focused child controls and never shows
/// a horizontal scrollbar.
/// </summary>
internal sealed class ScrollPanel : Panel
{
    public ScrollPanel()
    {
        AutoScroll = true;
        HorizontalScroll.Maximum = 0;
        HorizontalScroll.Enabled = false;
        HorizontalScroll.Visible = false;
        DoubleBuffered = true;
    }

    protected override Point ScrollToControl(Control activeControl) => DisplayRectangle.Location;
}

/// <summary>White rounded card with a heading and a vertical content flow. The width is in real pixels.</summary>
internal sealed class Card : Panel
{
    private readonly FlowLayoutPanel _flow;

    public Card(int width, string? heading = null, string? description = null)
    {
        BackColor = Theme.Background;
        Padding = Pad(20, 16, 20, 16);
        Margin = Pad(0, 0, 0, 16);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimumSize = new Size(width, 0);
        MaximumSize = new Size(width, 0);
        DoubleBuffered = true;

        _flow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Card,
            Location = new Point(Px(20), Px(16)),
            MaximumSize = new Size(width - Px(40), 0),
        };
        Controls.Add(_flow);

        if (heading is not null)
        {
            _flow.Controls.Add(Theme.MakeLabel(heading, Theme.Heading));
        }

        if (description is not null)
        {
            var label = Theme.MakeLabel(description, Theme.Small, Theme.Muted, width - Px(48));
            label.Margin = Pad(0, 0, 0, 8);
            _flow.Controls.Add(label);
        }
    }

    public int ContentWidth => MaximumSize.Width - Px(40);

    public T Add<T>(T control) where T : Control
    {
        _flow.Controls.Add(control);
        return control;
    }

    /// <summary>
    /// Hides everything added so far behind a button, for settings hardly anybody needs.
    /// </summary>
    public Card Collapse(string title)
    {
        var content = _flow.Controls.Cast<Control>().ToArray();
        var toggle = Theme.Secondary(string.Empty);
        var open = true;
        void Toggle()
        {
            open = !open;
            _flow.SuspendLayout();
            foreach (var control in content)
            {
                control.Visible = open;
            }

            toggle.Text = (open ? "▾  " : "▸  ") + title;
            _flow.ResumeLayout(performLayout: true);
        }

        toggle.Click += (_, _) => Toggle();
        Toggle();
        _flow.Controls.Add(toggle);
        _flow.Controls.SetChildIndex(toggle, 0);
        return this;
    }

    /// <summary>A labelled row: caption on the left (fixed width), editor(s) on the right.</summary>
    public FlowLayoutPanel Row(string caption, params Control[] editors)
    {
        var row = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Card,
            Margin = Pad(0, 2, 0, 2),
        };
        var label = Theme.MakeLabel(caption, Theme.Body, Theme.Text);
        label.AutoSize = false;
        label.Size = Px(170, 30);
        label.TextAlign = ContentAlignment.MiddleLeft;
        row.Controls.Add(label);
        label.Margin = Padding.Empty;
        label.Anchor = AnchorStyles.None; // = centred on the row, next to a taller field or button
        foreach (var editor in editors)
        {
            editor.Anchor = AnchorStyles.None;
            row.Controls.Add(editor);
        }

        _flow.Controls.Add(row);
        return row;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Theme.RoundedRect(rect, Px(10));
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var fill = new SolidBrush(Theme.Card);
        using var pen = new Pen(Theme.Border);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(pen, path);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        Invalidate();
    }
}

/// <summary>
/// Click the box and press a key combination to record it. Backspace/Delete clears (= disabled).
/// Raises <see cref="CaptureStateChanged"/> so global hotkeys can be suspended while recording.
/// </summary>
internal sealed class HotkeyBox : TextBox
{
    private string _value = string.Empty;

    public event Action<bool>? CaptureStateChanged;

    public HotkeyBox(bool allowNoModifier = false)
    {
        AllowNoModifier = allowNoModifier;
        ReadOnly = true;
        Width = Px(240);
        Font = Theme.BodyBold;
        BackColor = Theme.Input;
        ForeColor = Theme.Text;
        BorderStyle = BorderStyle.FixedSingle;
        Cursor = Cursors.Hand;
        TextAlign = HorizontalAlignment.Center;
        Margin = Pad(0, 4, 8, 4);
        ShortcutsEnabled = false;
    }

    public bool AllowNoModifier { get; }

    /// <summary>Config form, e.g. "Ctrl+Alt+Space"; empty = disabled.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Value
    {
        get => _value;
        set
        {
            _value = value ?? string.Empty;
            Text = HotkeyDefinition.TryParse(_value, out var hk, out _) ? hk.ToDisplayString() : "– aus –";
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        BackColor = Theme.AccentSoft;
        Text = "Tastenkombination drücken …";
        CaptureStateChanged?.Invoke(true);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        BackColor = Theme.Input;
        Value = _value;
        CaptureStateChanged?.Invoke(false);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        const int WmKeydown = 0x0100;
        const int WmSyskeydown = 0x0104;
        if (msg.Msg is not (WmKeydown or WmSyskeydown))
        {
            return base.ProcessCmdKey(ref msg, keyData);
        }

        var key = keyData & Keys.KeyCode;
        var mods = keyData & Keys.Modifiers;
        var win = (GetKeyState(0x5B) & 0x8000) != 0 || (GetKeyState(0x5C) & 0x8000) != 0;

        if (key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin)
        {
            return true; // wait for the main key
        }

        if (mods == Keys.None && !win && key is Keys.Back or Keys.Delete)
        {
            Value = string.Empty;
            Parent?.SelectNextControl(this, true, true, true, true);
            return true;
        }

        if (mods == Keys.None && !win && key == Keys.Tab)
        {
            return base.ProcessCmdKey(ref msg, keyData);
        }

        var hasModifier = mods != Keys.None || win;
        var isFunctionKey = key is >= Keys.F1 and <= Keys.F24 or Keys.Escape or Keys.Pause or Keys.Scroll;
        if (!hasModifier && !isFunctionKey && !AllowNoModifier)
        {
            Text = "Bitte mit Strg/Alt/Umschalt/Win kombinieren";
            return true;
        }

        var definition = new HotkeyDefinition(
            mods.HasFlag(Keys.Control),
            mods.HasFlag(Keys.Alt),
            mods.HasFlag(Keys.Shift),
            win,
            key);
        Value = definition.ToString();
        Parent?.SelectNextControl(this, true, true, true, true);
        return true;
    }

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int nVirtKey);
}

/// <summary>Flat button that stays readable when disabled: Windows would draw black text on the dark designs.</summary>
internal sealed class ThemedButton : Button
{
    protected override void OnPaint(PaintEventArgs pevent)
    {
        if (Enabled)
        {
            base.OnPaint(pevent);
            return;
        }

        pevent.Graphics.Clear(Theme.Card);
        ControlPaint.DrawBorder(pevent.Graphics, ClientRectangle, Theme.Border, ButtonBorderStyle.Solid);
        TextRenderer.DrawText(pevent.Graphics, Text, Font, ClientRectangle, Theme.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Sidebar navigation entry.</summary>
internal sealed class NavButton : Button
{
    private bool _selected;

    public NavButton(string icon, string text)
    {
        Text = $"   {icon}   {text}";
        UseMnemonic = false;
        TextAlign = ContentAlignment.MiddleLeft;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        FlatAppearance.MouseOverBackColor = Theme.SidebarHover;
        BackColor = Theme.Sidebar;
        ForeColor = Theme.SidebarText;
        Font = Theme.Body;
        Height = Px(42);
        Dock = DockStyle.Top;
        Cursor = Cursors.Hand;
        UseVisualStyleBackColor = false;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            BackColor = value ? Theme.SidebarHover : Theme.Sidebar;
            ForeColor = value ? Color.White : Theme.SidebarText;
            Font = value ? Theme.BodyBold : Theme.Body;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        base.OnPaint(pevent);
        if (_selected)
        {
            using var brush = new SolidBrush(Theme.Accent);
            pevent.Graphics.FillRectangle(brush, 0, Px(6), Px(4), Height - Px(12));
        }
    }
}

/// <summary>Coloured status dot.</summary>
internal sealed class StatusDot : Control
{
    private Color _color = Theme.Success;

    public StatusDot()
    {
        Size = Px(18, 18);
        DoubleBuffered = true;
        Margin = Pad(0, 10, 10, 0);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color DotColor
    {
        get => _color;
        set
        {
            _color = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var halo = new SolidBrush(Color.FromArgb(50, _color));
        using var dot = new SolidBrush(_color);
        e.Graphics.FillEllipse(halo, 0, 0, Width - 1, Height - 1);
        e.Graphics.FillEllipse(dot, Px(4), Px(4), Width - Px(9), Height - Px(9));
    }
}
