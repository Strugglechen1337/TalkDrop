using System.Drawing.Drawing2D;

namespace TalkDrop.App.Ui;

/// <summary>
/// Small floating status pill (bottom centre of the active screen). Never takes focus,
/// so the text still lands in the window the user is typing in.
/// </summary>
internal sealed class RecordingOverlay : Form
{
    private const int WsExToolWindow = 0x80;
    private const int WsExTopmost = 0x8;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExTransparent = 0x20;

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 80 };
    private readonly float[] _levels = new float[24];
    private Func<float>? _levelSource;
    private DateTime _since = DateTime.Now;
    private AppState _state = AppState.Idle;
    private string _text = string.Empty;

    public RecordingOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(300, 52);
        BackColor = Color.FromArgb(17, 24, 39);
        DoubleBuffered = true;
        using (var shape = Theme.RoundedRect(new RectangleF(0, 0, Width, Height), Height / 2f))
        {
            Region = new Region(shape);
        }

        _timer.Tick += (_, _) => Tick();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExToolWindow | WsExTopmost | WsExNoActivate | WsExTransparent;
            return cp;
        }
    }

    public void ShowState(AppState state, string text, Func<float>? levelSource)
    {
        if (state is AppState.Idle or AppState.Error)
        {
            _timer.Stop();
            Hide();
            _state = state;
            return;
        }

        if (state != _state)
        {
            _since = DateTime.Now;
            Array.Clear(_levels);
        }

        _state = state;
        _text = text;
        _levelSource = levelSource;

        var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(screen.Left + (screen.Width - Width) / 2, screen.Bottom - Height - 28);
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
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var color = Theme.StateColor(_state);
        var pulse = (float)(0.6 + 0.4 * Math.Sin((DateTime.Now - _since).TotalMilliseconds / 250.0));
        using (var halo = new SolidBrush(Color.FromArgb((int)(90 * pulse), color)))
        using (var dot = new SolidBrush(color))
        {
            g.FillEllipse(halo, 14, Height / 2f - 11, 22, 22);
            g.FillEllipse(dot, 19, Height / 2f - 6, 12, 12);
        }

        var elapsed = DateTime.Now - _since;
        var label = _state is AppState.Recording or AppState.Listening
            ? $"{_text}  {elapsed:m\\:ss}"
            : _text;
        using (var font = new Font("Segoe UI Semibold", 10f))
        using (var brush = new SolidBrush(Color.White))
        {
            g.DrawString(label, font, brush, 44, Height / 2f - 10);
        }

        if (_state is AppState.Recording or AppState.Listening)
        {
            using var bar = new SolidBrush(Color.FromArgb(200, color));
            var x0 = Width - 18 - _levels.Length * 4;
            for (var i = 0; i < _levels.Length; i++)
            {
                var h = 3 + _levels[i] * (Height - 22);
                g.FillRectangle(bar, x0 + i * 4, Height / 2f - h / 2, 2.5f, h);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
        }

        base.Dispose(disposing);
    }
}
