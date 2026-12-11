using System.Drawing.Drawing2D;

namespace TalkDrop.App.Ui;

/// <summary>Colours, fonts and small control factories for a clean, flat look.</summary>
internal static class Theme
{
    public static bool IsDark { get; private set; }

    public static Color Accent { get; private set; } = Color.FromArgb(37, 99, 235);
    public static Color AccentDark { get; private set; } = Color.FromArgb(29, 78, 216);
    public static Color AccentSoft { get; private set; } = Color.FromArgb(219, 234, 254);
    public static Color Violet { get; private set; } = Color.FromArgb(124, 58, 237);
    public static Color Sidebar { get; private set; } = Color.FromArgb(17, 24, 39);
    public static Color SidebarHover { get; private set; } = Color.FromArgb(31, 41, 55);
    public static Color SidebarText { get; private set; } = Color.FromArgb(156, 163, 175);
    public static Color Background { get; private set; } = Color.FromArgb(243, 244, 246);
    public static Color Card { get; private set; } = Color.White;
    public static Color Input { get; private set; } = Color.White;
    public static Color Border { get; private set; } = Color.FromArgb(229, 231, 235);
    public static Color Text { get; private set; } = Color.FromArgb(17, 24, 39);
    public static Color Muted { get; private set; } = Color.FromArgb(107, 114, 128);
    public static Color Danger { get; private set; } = Color.FromArgb(220, 38, 38);
    public static Color Success { get; private set; } = Color.FromArgb(22, 163, 74);
    public static Color Warning { get; private set; } = Color.FromArgb(217, 119, 6);

    /// <summary>"auto" follows the Windows app theme; call before creating any window.</summary>
    public static void Initialize(string? mode)
    {
        IsDark = mode switch
        {
            "dark" => true,
            "light" => false,
            _ => WindowsUsesDarkTheme(),
        };

        if (!IsDark)
        {
            return;
        }

        Accent = Color.FromArgb(59, 130, 246);
        AccentDark = Color.FromArgb(37, 99, 235);
        AccentSoft = Color.FromArgb(30, 58, 138);
        Sidebar = Color.FromArgb(10, 14, 23);
        SidebarHover = Color.FromArgb(30, 36, 50);
        Background = Color.FromArgb(17, 24, 39);
        Card = Color.FromArgb(31, 41, 55);
        Input = Color.FromArgb(17, 24, 39);
        Border = Color.FromArgb(55, 65, 81);
        Text = Color.FromArgb(243, 244, 246);
        Muted = Color.FromArgb(156, 163, 175);
        Danger = Color.FromArgb(248, 113, 113);
        Success = Color.FromArgb(74, 222, 128);
        Warning = Color.FromArgb(251, 191, 36);
    }

    private static bool WindowsUsesDarkTheme()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch
        {
            return false;
        }
    }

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
            BackColor = Card,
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
        BackColor = Input,
        ForeColor = Text,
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
        BackColor = Input,
        ForeColor = Text,
        Margin = new Padding(0, 4, 8, 4),
    };

    public static ComboBox Combo(params string[] items)
    {
        var combo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 240,
            Font = Body,
            BackColor = Input,
            ForeColor = Text,
            FlatStyle = IsDark ? FlatStyle.Flat : FlatStyle.Standard,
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
