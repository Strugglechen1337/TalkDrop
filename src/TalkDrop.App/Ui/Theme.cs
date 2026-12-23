using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using static TalkDrop.App.Ui.Dpi;

namespace TalkDrop.App.Ui;

/// <summary>Colours, fonts and small control factories for a clean, flat look.</summary>
internal static class Theme
{
    public static string CurrentMode { get; private set; } = "light";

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

    // Overlay-specific styling (allows Neon / Matrix / Synthwave glow pills).
    public static Color OverlayBack { get; private set; } = Color.FromArgb(17, 24, 39);
    public static Color OverlayBorder { get; private set; } = Color.FromArgb(71, 85, 105);
    public static Color OverlayBorderAlt { get; private set; } = Color.FromArgb(99, 102, 241);
    public static Color OverlayText { get; private set; } = Color.White;
    public static Color OverlaySubText { get; private set; } = Color.FromArgb(203, 213, 225);
    public static Color? OverlayWaveStart { get; private set; }
    public static Color? OverlayWaveEnd { get; private set; }
    public static bool OverlayMonoFont { get; private set; }

    /// <summary>"auto" follows the Windows app theme; supports "light", "dark", "cyberpunk", "matrix", "synthwave".</summary>
    public static void Initialize(string? mode)
    {
        var normalized = (mode ?? "auto").Trim().ToLowerInvariant();
        if (normalized == "auto")
        {
            normalized = WindowsUsesDarkTheme() ? "dark" : "light";
        }

        CurrentMode = normalized;
        ResetLightDefaults();

        switch (normalized)
        {
            case "dark":
                IsDark = true;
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
                OverlayBack = Color.FromArgb(15, 23, 42);
                OverlayBorder = Color.FromArgb(51, 65, 85);
                OverlayBorderAlt = Color.FromArgb(99, 102, 241);
                break;

            case "cyberpunk":
                IsDark = true;
                Accent = Color.FromArgb(255, 42, 133);        // Neon Magenta
                AccentDark = Color.FromArgb(217, 24, 109);
                AccentSoft = Color.FromArgb(59, 18, 66);
                Violet = Color.FromArgb(0, 240, 255);         // Electric Cyan
                Sidebar = Color.FromArgb(8, 4, 18);
                SidebarHover = Color.FromArgb(28, 14, 52);
                SidebarText = Color.FromArgb(178, 162, 214);
                Background = Color.FromArgb(13, 7, 28);
                Card = Color.FromArgb(23, 14, 46);
                Input = Color.FromArgb(11, 6, 23);
                Border = Color.FromArgb(82, 39, 122);
                Text = Color.FromArgb(245, 240, 255);
                Muted = Color.FromArgb(167, 153, 199);
                Danger = Color.FromArgb(255, 42, 133);
                Success = Color.FromArgb(0, 240, 255);
                Warning = Color.FromArgb(252, 238, 10);       // Cyber Yellow
                OverlayBack = Color.FromArgb(11, 6, 23);
                OverlayBorder = Color.FromArgb(255, 42, 133);
                OverlayBorderAlt = Color.FromArgb(0, 240, 255);
                OverlayText = Color.FromArgb(248, 245, 255);
                OverlaySubText = Color.FromArgb(165, 243, 252);
                OverlayWaveStart = Color.FromArgb(0, 240, 255);
                OverlayWaveEnd = Color.FromArgb(255, 42, 133);
                break;

            case "matrix":
                IsDark = true;
                Accent = Color.FromArgb(0, 210, 90);          // Phosphor Green
                AccentDark = Color.FromArgb(0, 168, 70);
                AccentSoft = Color.FromArgb(8, 42, 18);
                Violet = Color.FromArgb(0, 255, 102);
                Sidebar = Color.FromArgb(2, 6, 3);
                SidebarHover = Color.FromArgb(10, 28, 14);
                SidebarText = Color.FromArgb(107, 168, 122);
                Background = Color.FromArgb(5, 11, 6);
                Card = Color.FromArgb(10, 22, 13);
                Input = Color.FromArgb(4, 9, 5);
                Border = Color.FromArgb(22, 78, 39);
                Text = Color.FromArgb(216, 255, 224);
                Muted = Color.FromArgb(107, 168, 122);
                Danger = Color.FromArgb(0, 255, 65);          // Bright Matrix Pulse
                Success = Color.FromArgb(0, 230, 118);
                Warning = Color.FromArgb(163, 255, 112);
                OverlayBack = Color.FromArgb(4, 10, 5);
                OverlayBorder = Color.FromArgb(0, 255, 65);
                OverlayBorderAlt = Color.FromArgb(0, 168, 70);
                OverlayText = Color.FromArgb(0, 255, 65);
                OverlaySubText = Color.FromArgb(134, 239, 172);
                OverlayWaveStart = Color.FromArgb(0, 180, 60);
                OverlayWaveEnd = Color.FromArgb(0, 255, 65);
                OverlayMonoFont = true;
                break;

            case "synthwave":
                IsDark = true;
                Accent = Color.FromArgb(255, 107, 53);        // Sunset Coral
                AccentDark = Color.FromArgb(224, 83, 34);
                AccentSoft = Color.FromArgb(62, 24, 68);
                Violet = Color.FromArgb(255, 209, 102);       // Sunset Gold
                Sidebar = Color.FromArgb(11, 5, 23);
                SidebarHover = Color.FromArgb(34, 17, 64);
                SidebarText = Color.FromArgb(196, 167, 214);
                Background = Color.FromArgb(19, 9, 36);
                Card = Color.FromArgb(30, 16, 56);
                Input = Color.FromArgb(15, 7, 29);
                Border = Color.FromArgb(76, 42, 122);
                Text = Color.FromArgb(255, 243, 232);
                Muted = Color.FromArgb(196, 167, 214);
                Danger = Color.FromArgb(255, 77, 121);
                Success = Color.FromArgb(255, 209, 102);
                Warning = Color.FromArgb(255, 159, 67);
                OverlayBack = Color.FromArgb(19, 9, 36);
                OverlayBorder = Color.FromArgb(255, 107, 53);
                OverlayBorderAlt = Color.FromArgb(255, 209, 102);
                OverlayText = Color.FromArgb(255, 245, 235);
                OverlaySubText = Color.FromArgb(253, 224, 152);
                OverlayWaveStart = Color.FromArgb(255, 107, 53);
                OverlayWaveEnd = Color.FromArgb(255, 209, 102);
                break;
        }
    }

    private static void ResetLightDefaults()
    {
        IsDark = false;
        Accent = Color.FromArgb(37, 99, 235);
        AccentDark = Color.FromArgb(29, 78, 216);
        AccentSoft = Color.FromArgb(219, 234, 254);
        Violet = Color.FromArgb(124, 58, 237);
        Sidebar = Color.FromArgb(17, 24, 39);
        SidebarHover = Color.FromArgb(31, 41, 55);
        SidebarText = Color.FromArgb(156, 163, 175);
        Background = Color.FromArgb(243, 244, 246);
        Card = Color.White;
        Input = Color.White;
        Border = Color.FromArgb(229, 231, 235);
        Text = Color.FromArgb(17, 24, 39);
        Muted = Color.FromArgb(107, 114, 128);
        Danger = Color.FromArgb(220, 38, 38);
        Success = Color.FromArgb(22, 163, 74);
        Warning = Color.FromArgb(217, 119, 6);
        OverlayBack = Color.FromArgb(17, 24, 39);
        OverlayBorder = Color.FromArgb(71, 85, 105);
        OverlayBorderAlt = Color.FromArgb(99, 102, 241);
        OverlayText = Color.White;
        OverlaySubText = Color.FromArgb(203, 213, 225);
        OverlayWaveStart = null;
        OverlayWaveEnd = null;
        OverlayMonoFont = false;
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

    public static readonly Font Title = new("Segoe UI Semibold", 18f * FontFactor);
    public static readonly Font Heading = new("Segoe UI Semibold", 11.5f * FontFactor);
    public static readonly Font Body = new("Segoe UI", 10f * FontFactor);
    public static readonly Font BodyBold = new("Segoe UI Semibold", 10f * FontFactor);
    public static readonly Font Small = new("Segoe UI", 9f * FontFactor);
    public static readonly Font Mono = new("Cascadia Mono", 9.5f * FontFactor);
    public static readonly Font Big = new("Segoe UI Semibold", 22f * FontFactor);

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
        var button = new ThemedButton
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlatStyle = FlatStyle.Flat,
            BackColor = Accent,
            ForeColor = Color.White,
            Font = BodyBold,
            Padding = Pad(14, 6, 14, 6),
            Margin = Pad(0, 4, 8, 4),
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
        var button = new ThemedButton
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlatStyle = FlatStyle.Flat,
            BackColor = Card,
            ForeColor = Text,
            Font = Body,
            Padding = Pad(12, 5, 12, 5),
            Margin = Pad(0, 4, 8, 4),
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
        Margin = Pad(0, 4, 0, 4),
        UseMnemonic = false,
    };

    public static TextBox MakeTextBox(int width = 320, bool password = false) => new()
    {
        Width = Px(width),
        Font = Body,
        BackColor = Input,
        ForeColor = Text,
        BorderStyle = BorderStyle.FixedSingle,
        UseSystemPasswordChar = password,
        Margin = Pad(0, 4, 8, 4),
    };

    public static CheckBox Check(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = Body,
        ForeColor = Text,
        Margin = Pad(0, 6, 0, 6),
    };

    public static NumericUpDown Number(decimal min, decimal max, decimal increment = 1, int decimals = 0) => new()
    {
        Minimum = min,
        Maximum = max,
        Increment = increment,
        DecimalPlaces = decimals,
        Width = Px(110),
        Font = Body,
        BackColor = Input,
        ForeColor = Text,
        Margin = Pad(0, 4, 8, 4),
    };

    public static ComboBox Combo(params string[] items)
    {
        var combo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = Px(240),
            Font = Body,
            BackColor = Input,
            ForeColor = Text,
            FlatStyle = IsDark ? FlatStyle.Flat : FlatStyle.Standard,
            Margin = Pad(0, 4, 8, 4),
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

    /// <summary>Styles the native Windows title bar to match the active dark/neon theme (Windows 10/11).</summary>
    public static void ApplyTitleBar(Form form)
    {
        if (!form.IsHandleCreated)
        {
            return;
        }

        try
        {
            var dark = IsDark ? 1 : 0;
            DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE

            if (IsDark)
            {
                var caption = ToColorRef(Sidebar);
                var text = ToColorRef(Text);
                DwmSetWindowAttribute(form.Handle, 35, ref caption, sizeof(int)); // DWMWA_CAPTION_COLOR (Win11)
                DwmSetWindowAttribute(form.Handle, 36, ref text, sizeof(int));    // DWMWA_TEXT_COLOR (Win11)
            }
        }
        catch
        {
            // Ignore on older Windows builds.
        }
    }

    private static int ToColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
