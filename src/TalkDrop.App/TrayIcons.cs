using System.Drawing.Drawing2D;

namespace TalkDrop.App;

internal enum TrayState
{
    Ready,
    Recording,
    Transcribing,
    Error,
}

/// <summary>Draws simple coloured status icons at runtime, so no .ico resources are needed.</summary>
internal static class TrayIcons
{
    private static readonly Dictionary<TrayState, Icon> Cache = new();

    public static Icon For(TrayState state)
    {
        if (Cache.TryGetValue(state, out var icon))
        {
            return icon;
        }

        var color = state switch
        {
            TrayState.Recording => Color.FromArgb(220, 38, 38),
            TrayState.Transcribing => Color.FromArgb(234, 160, 20),
            TrayState.Error => Color.FromArgb(120, 20, 20),
            _ => Color.FromArgb(37, 99, 235),
        };

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var fill = new SolidBrush(color);
            g.FillEllipse(fill, 2, 2, 28, 28);

            // simple microphone glyph
            using var white = new SolidBrush(Color.White);
            using var pen = new Pen(Color.White, 2.5f);
            g.FillRectangle(white, 13, 7, 6, 12);
            g.FillEllipse(white, 13, 4, 6, 6);
            g.FillEllipse(white, 13, 16, 6, 6);
            g.DrawArc(pen, 9, 10, 14, 13, 0, 180);
            g.DrawLine(pen, 16, 23, 16, 27);
        }

        icon = Icon.FromHandle(bmp.GetHicon());
        Cache[state] = icon;
        return icon;
    }
}
