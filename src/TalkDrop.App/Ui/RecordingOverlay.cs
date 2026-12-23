using System.Drawing.Drawing2D;

namespace TalkDrop.App.Ui;

/// <summary>
/// Small floating status pill (bottom centre of the active screen). Never takes focus,
/// so the text still lands in the window the user is typing in. All numbers are logical pixels;
/// <see cref="Dpi.Factor"/> is applied when sizing the window and once for the whole drawing.
/// </summary>
internal sealed class RecordingOverlay : Form
{
    private const int WsExToolWindow = 0x80;
    private const int WsExTopmost = 0x8;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExTransparent = 0x20;

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 80 };
    private readonly System.Windows.Forms.Timer _toastTimer = new() { Interval = 1800 };
    private readonly float[] _levels = new float[24];
    private Func<float>? _levelSource;
    private DateTime _since = DateTime.Now;
    private AppState _state = AppState.Idle;
    private string _text = string.Empty;
    private string? _preview;
    private (Size Size, bool Preview) _shape;
    private bool _cloudActive;
    private bool _toastActive;
    private string _toastText = string.Empty;
    private Color _toastAccent = Color.FromArgb(129, 140, 248);
    private int _toastIndex = -1;
    private int _toastCount;

    public RecordingOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        SetLogicalSize(new Size(300, 52));
        BackColor = Color.FromArgb(17, 24, 39);
        DoubleBuffered = true;

        _timer.Tick += (_, _) => Tick();
        _toastTimer.Tick += (_, _) => DismissToast();
    }

    protected override bool ShowWithoutActivation => true;

    /// <summary>Live transcript preview shown under the status line (null hides it).</summary>
    public void ShowPreview(string? text)
    {
        var preview = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        if (preview is { Length: > 70 })
        {
            preview = "… " + preview[^68..];
        }

        if (preview == _preview)
        {
            return;
        }

        _preview = preview;
        if (SetLogicalSize(ComputeSize()))
        {
            Reposition();
        }

        Invalidate();
    }

    private bool SetLogicalSize(Size size)
    {
        var shape = (size, _preview is not null);
        if (shape == _shape)
        {
            return false;
        }

        _shape = shape;
        Size = Dpi.Px(size.Width, size.Height);
        ApplyShape();
        return true;
    }

    private Size ComputeSize()
    {
        if (_preview is not null)
        {
            return new Size(520, 78);
        }

        if (_toastActive)
        {
            return ToastSize();
        }

        var sample = _state is AppState.Recording or AppState.Listening
            ? $"{_text}  00:00"
            : _text;
        using var font = CreateOverlayFont();
        var textWidth = TextRenderer.MeasureText(sample, font).Width;
        var waveWidth = _state is AppState.Recording or AppState.Listening ? _levels.Length * 4 + 28 : 24;
        var needed = 44 + textWidth + waveWidth;
        return new Size(Math.Clamp(needed, 300, 520), 52);
    }

    private Size ToastSize()
    {
        if (_toastCount > 0)
        {
            return new Size(340, 52);
        }

        using var font = CreateOverlayFont();
        return new Size(Math.Clamp(64 + TextRenderer.MeasureText(_toastText, font).Width, 300, 520), 52);
    }

    private static Font CreateOverlayFont() =>
        Theme.OverlayMonoFont
            ? new Font("Cascadia Mono", 12.7f, FontStyle.Bold, GraphicsUnit.Pixel)
            : new Font("Segoe UI Semibold", 13.3f, GraphicsUnit.Pixel);

    private static Color Lerp(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.A + (b.A - a.A) * t),
        (int)(a.R + (b.R - a.R) * t),
        (int)(a.G + (b.G - a.G) * t),
        (int)(a.B + (b.B - a.B) * t));

    private void ApplyShape()
    {
        using var shape = Theme.RoundedRect(new RectangleF(0, 0, Width, Height), _preview is null ? Height / 2f : 18f * Dpi.Factor);
        Region = new Region(shape);
    }

    private void Reposition()
    {
        var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(screen.Left + (screen.Width - Width) / 2, screen.Bottom - Height - Dpi.Px(28));
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExToolWindow | WsExTopmost | WsExNoActivate | WsExTransparent;
            return cp;
        }
    }

    /// <summary>Briefly flashes a non-focusing status pill (e.g. after switching dictation style or engine).</summary>
    public void ShowToast(string text, Color accent, int activeIndex = -1, int totalCount = 0, int durationMs = 1800)
    {
        if (_state is not (AppState.Idle or AppState.Error))
        {
            return; // Active recording/transcribing overlay stays visible.
        }

        _toastActive = true;
        _toastText = text;
        _toastAccent = accent;
        _toastIndex = activeIndex;
        _toastCount = totalCount;
        _preview = null;

        SetLogicalSize(ToastSize());

        Reposition();
        if (!Visible)
        {
            Show();
        }

        _toastTimer.Stop();
        _toastTimer.Interval = durationMs;
        _toastTimer.Start();
        Invalidate();
    }

    private void DismissToast()
    {
        _toastTimer.Stop();
        _toastActive = false;
        if (_state is AppState.Idle or AppState.Error)
        {
            Hide();
        }
        else
        {
            Invalidate();
        }
    }

    public void ShowState(AppState state, string text, Func<float>? levelSource, bool isCloud = false)
    {
        if (state is AppState.Idle or AppState.Error)
        {
            _timer.Stop();
            ShowPreview(null);
            _state = state;
            _cloudActive = false;
            if (!_toastActive)
            {
                Hide();
            }

            return;
        }

        _toastTimer.Stop();
        _toastActive = false;

        if (state != _state)
        {
            _since = DateTime.Now;
            Array.Clear(_levels);
        }

        _state = state;
        _text = text;
        _levelSource = levelSource;
        _cloudActive = isCloud;

        SetLogicalSize(ComputeSize());

        Reposition();
        if (!Visible)
        {
            Show();
        }

        _timer.Start();
        Invalidate();
    }

    private void Tick()
    {
        var level = _levelSource?.Invoke() ?? 0f;
        Array.Copy(_levels, 1, _levels, 0, _levels.Length - 1);
        _levels[^1] = Math.Clamp(level * 9f, 0f, 1f);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(Dpi.Factor, Dpi.Factor);
        var (width, height) = (_shape.Size.Width, _shape.Size.Height);
        var bounds = new Rectangle(0, 0, width, height);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        // Themed pill background + subtle outer glow border (Cyberpunk / Matrix / Synthwave / Dark).
        var radius = _preview is null ? height / 2f : 18f;
        using (var bgBrush = new SolidBrush(Theme.OverlayBack))
        {
            g.FillRectangle(bgBrush, bounds);
        }

        var borderRect = new RectangleF(1.25f, 1.25f, width - 2.5f, height - 2.5f);
        using (var borderPath = Theme.RoundedRect(borderRect, Math.Max(4f, radius - 1f)))
        using (var borderBrush = new LinearGradientBrush(bounds, Theme.OverlayBorder, Theme.OverlayBorderAlt, LinearGradientMode.Horizontal))
        using (var glowPen = new Pen(Color.FromArgb(75, Theme.OverlayBorder), 4.5f))
        using (var borderPen = new Pen(borderBrush, 1.8f))
        {
            g.DrawPath(glowPen, borderPath);
            g.DrawPath(borderPen, borderPath);
        }

        var band = 52f;
        if (_toastActive)
        {
            var toastAccent = Theme.OverlayWaveEnd ?? _toastAccent;
            using (var halo = new SolidBrush(Color.FromArgb(95, toastAccent)))
            using (var dot = new SolidBrush(toastAccent))
            {
                g.FillEllipse(halo, 14, band / 2f - 11, 22, 22);
                g.FillEllipse(dot, 19, band / 2f - 6, 12, 12);
            }

            using (var font = CreateOverlayFont())
            using (var brush = new SolidBrush(Theme.OverlayText))
            {
                g.DrawString(_toastText, font, brush, 44, band / 2f - 10);
            }

            if (_toastCount > 1)
            {
                var spacing = 12f;
                var startX = width - 20f - (_toastCount - 1) * spacing;
                for (var i = 0; i < _toastCount; i++)
                {
                    var active = i == _toastIndex;
                    var d = active ? 8f : 6f;
                    using var b = new SolidBrush(active ? toastAccent : Color.FromArgb(95, Theme.OverlaySubText));
                    g.FillEllipse(b, startX + i * spacing - d / 2f, band / 2f - d / 2f, d, d);
                }
            }

            return;
        }

        var color = Theme.StateColor(_state);
        var ms = (DateTime.Now - _since).TotalMilliseconds;
        var pulse = (float)(0.6 + 0.4 * Math.Sin(ms / 250.0));
        if (_cloudActive)
        {
            var floatY = (float)(Math.Sin(ms / 320.0) * 2.0);
            var cloudColor = Theme.OverlayWaveStart ?? Color.FromArgb(56, 189, 248);
            DrawPulsingCloud(g, 25f, band / 2f + floatY, cloudColor, pulse);
        }
        else
        {
            using var halo = new SolidBrush(Color.FromArgb((int)(110 * pulse), color));
            using var dot = new SolidBrush(color);
            g.FillEllipse(halo, 14, band / 2f - 11, 22, 22);
            g.FillEllipse(dot, 19, band / 2f - 6, 12, 12);
        }

        var elapsed = DateTime.Now - _since;
        var label = _state is AppState.Recording or AppState.Listening
            ? $"{_text}  {elapsed:m\\:ss}"
            : _text;
        var showWave = _state is AppState.Recording or AppState.Listening;
        var waveX0 = width - 18 - _levels.Length * 4;
        var maxTextWidth = showWave ? Math.Max(80, waveX0 - 52) : width - 60;

        using (var font = CreateOverlayFont())
        using (var brush = new SolidBrush(Theme.OverlayText))
        using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        {
            g.DrawString(label, font, brush, new RectangleF(44, band / 2f - 10, maxTextWidth, 24), sf);
        }

        if (_preview is not null)
        {
            using var font = Theme.OverlayMonoFont ? new Font("Cascadia Mono", 12f, GraphicsUnit.Pixel) : new Font("Segoe UI", 12.7f, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(Theme.OverlaySubText);
            g.DrawString(_preview, font, brush, new RectangleF(20, band - 8, width - 40, height - band + 4));
        }

        if (showWave)
        {
            var waveStart = Theme.OverlayWaveStart ?? color;
            var waveEnd = Theme.OverlayWaveEnd ?? color;
            for (var i = 0; i < _levels.Length; i++)
            {
                var t = _levels.Length > 1 ? i / (float)(_levels.Length - 1) : 0f;
                var barColor = Lerp(waveStart, waveEnd, t);
                var h = Math.Max(4f, 4f + _levels[i] * (band - 22));
                var x = waveX0 + i * 4f;
                var y = band / 2f - h / 2f;
                using var barPath = Theme.RoundedRect(new RectangleF(x, y, 2.8f, h), 1.4f);
                using var bar = new SolidBrush(Color.FromArgb(225, barColor));
                g.FillPath(bar, barPath);
            }
        }
    }

    private static void DrawPulsingCloud(Graphics g, float cx, float cy, Color color, float pulse)
    {
        // Soft pulsing cloud aura + crisp vector cloud silhouette (signals active cloud API work).
        using (var glow = new SolidBrush(Color.FromArgb((int)(75 * pulse), color)))
        {
            g.FillEllipse(glow, cx - 15f, cy - 11f, 30f, 22f);
        }

        using var fill = new SolidBrush(color);
        g.FillEllipse(fill, cx - 10f, cy - 2f, 9f, 9f);
        g.FillEllipse(fill, cx - 5f, cy - 8f, 11f, 11f);
        g.FillEllipse(fill, cx + 2f, cy - 3f, 8.5f, 8.5f);
        g.FillRectangle(fill, cx - 5.5f, cy + 1f, 12f, 6f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _toastTimer.Dispose();
        }

        base.Dispose(disposing);
    }
}
