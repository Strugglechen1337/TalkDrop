using System.Drawing.Drawing2D;

namespace TalkDrop.App.Ui;

/// <summary>Colours, fonts and small control factories for a clean, flat look.</summary>
internal static class Theme
{
    public static readonly Color Accent = Color.FromArgb(37, 99, 235);
    public static readonly Color AccentDark = Color.FromArgb(29, 78, 216);
    public static readonly Color AccentSoft = Color.FromArgb(219, 234, 254);
    public static readonly Color Violet = Color.FromArgb(124, 58, 237);
    public static readonly Color Sidebar = Color.FromArgb(17, 24, 39);
    public static readonly Color SidebarHover = Color.FromArgb(31, 41, 55);
    public static readonly Color SidebarText = Color.FromArgb(156, 163, 175);
    public static readonly Color Background = Color.FromArgb(243, 244, 246);
    public static readonly Color Card = Color.White;
    public static readonly Color Border = Color.FromArgb(229, 231, 235);
    public static readonly Color Text = Color.FromArgb(17, 24, 39);
    public static readonly Color Muted = Color.FromArgb(107, 114, 128);
    public static readonly Color Danger = Color.FromArgb(220, 38, 38);
    public static readonly Color Success = Color.FromArgb(22, 163, 74);
    public static readonly Color Warning = Color.FromArgb(217, 119, 6);

    public static readonly Font Title = new("Segoe UI Semibold", 18f);
    public static readonly Font Heading = new("Segoe UI Semibold", 11.5f);
    public static readonly Font Body = new("Segoe UI", 10f);
    public static readonly Font BodyBold = new("Segoe UI Semibold", 10f);
    public static readonly Font Small = new("Segoe UI", 9f);
    public static readonly Font Mono = new("Cascadia Mono", 9.5f);
    public static readonly Font Big = new("Segoe UI Semibold", 22f);

    public static Color StateColor(AppState state) => state switch
    {
        AppState.Recording => Danger,
        AppState.Listening => Violet,
        AppState.Transcribing or AppState.Loading => Warning,
        AppState.Error => Color.FromArgb(127, 29, 29),
        _ => Success,
    };

    public static Button Primary(string text, EventHandler? click = null)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlatStyle = FlatStyle.Flat,
            BackColor = Accent,
            ForeColor = Color.White,
            Font = BodyBold,
            Padding = new Padding(14, 6, 14, 6),
            Margin = new Padding(0, 4, 8, 4),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = AccentDark;
        if (click is not null)
        {
            button.Click += click;
        }

        return button;
    }

    public static Button Secondary(string text, EventHandler? click = null)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            ForeColor = Text,
            Font = Body,
            Padding = new Padding(12, 5, 12, 5),
            Margin = new Padding(0, 4, 8, 4),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        button.FlatAppearance.BorderColor = Border;
        button.FlatAppearance.MouseOverBackColor = Background;
        if (click is not null)
        {
            button.Click += click;
        }

        return button;
    }

    public static Label MakeLabel(string text, Font? font = null, Color? color = null, int maxWidth = 0) => new()
    {
        Text = text,
        AutoSize = true,
        Font = font ?? Body,
        ForeColor = color ?? Text,
        MaximumSize = maxWidth > 0 ? new Size(maxWidth, 0) : Size.Empty,
        Margin = new Padding(0, 4, 0, 4),
        UseMnemonic = false,
    };

    public static TextBox MakeTextBox(int width = 320, bool password = false) => new()
    {
        Width = width,
        Font = Body,
        BorderStyle = BorderStyle.FixedSingle,
        UseSystemPasswordChar = password,
        Margin = new Padding(0, 4, 8, 4),
    };

    public static CheckBox Check(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = Body,
        ForeColor = Text,
        Margin = new Padding(0, 6, 0, 6),
    };

    public static NumericUpDown Number(decimal min, decimal max, decimal increment = 1, int decimals = 0) => new()
    {
        Minimum = min,
        Maximum = max,
        Increment = increment,
        DecimalPlaces = decimals,
        Width = 110,
        Font = Body,
        Margin = new Padding(0, 4, 8, 4),
    };

    public static ComboBox Combo(params string[] items)
    {
        var combo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 240,
            Font = Body,
            Margin = new Padding(0, 4, 8, 4),
        };
        combo.Items.AddRange(items);
        return combo;
    }

    public static GraphicsPath RoundedRect(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>The TalkDrop mark: a drop with three sound bars, drawn at any size.</summary>
    public static void DrawLogo(Graphics g, RectangleF bounds, Color top, Color bottom, Color bars)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var w = bounds.Width;
        var h = bounds.Height;
        var x = bounds.X;
        var y = bounds.Y;

        using var drop = new GraphicsPath();
        drop.AddBezier(x + w * 0.5f, y + h * 0.02f, x + w * 0.62f, y + h * 0.2f, x + w * 0.92f, y + h * 0.45f, x + w * 0.92f, y + h * 0.63f);
        drop.AddBezier(x + w * 0.92f, y + h * 0.63f, x + w * 0.92f, y + h * 0.85f, x + w * 0.73f, y + h * 0.98f, x + w * 0.5f, y + h * 0.98f);
        drop.AddBezier(x + w * 0.5f, y + h * 0.98f, x + w * 0.27f, y + h * 0.98f, x + w * 0.08f, y + h * 0.85f, x + w * 0.08f, y + h * 0.63f);
        drop.AddBezier(x + w * 0.08f, y + h * 0.63f, x + w * 0.08f, y + h * 0.45f, x + w * 0.38f, y + h * 0.2f, x + w * 0.5f, y + h * 0.02f);
        drop.CloseFigure();

        using (var brush = new LinearGradientBrush(new PointF(x, y), new PointF(x + w, y + h), top, bottom))
        {
            g.FillPath(brush, drop);
        }

        using var barBrush = new SolidBrush(bars);
        var barWidth = w * 0.1f;
        var cy = y + h * 0.66f;
        float[] heights = [0.16f, 0.3f, 0.2f];
        float[] xs = [0.3f, 0.45f, 0.6f];
        for (var i = 0; i < 3; i++)
        {
            var bh = h * heights[i];
            using var bar = RoundedRect(new RectangleF(x + w * xs[i], cy - bh / 2, barWidth, bh), barWidth / 2);
            g.FillPath(barBrush, bar);
        }
    }
}
