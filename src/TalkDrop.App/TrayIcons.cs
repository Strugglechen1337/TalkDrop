using TalkDrop.App.Ui;

namespace TalkDrop.App;

internal enum TrayState
{
    Ready,
    Recording,
    Listening,
    Transcribing,
    Error,
}

/// <summary>Draws the TalkDrop drop in a state colour at runtime, so no .ico per state is needed.</summary>
internal static class TrayIcons
{
    private static readonly Dictionary<TrayState, Icon> Cache = new();

    public static Icon For(TrayState state)
    {
        if (Cache.TryGetValue(state, out var icon))
        {
            return icon;
        }

        var (top, bottom) = state switch
        {
            TrayState.Recording => (Color.FromArgb(248, 113, 113), Color.FromArgb(220, 38, 38)),
            TrayState.Listening => (Color.FromArgb(196, 181, 253), Color.FromArgb(124, 58, 237)),
            TrayState.Transcribing => (Color.FromArgb(252, 211, 77), Color.FromArgb(217, 119, 6)),
            TrayState.Error => (Color.FromArgb(185, 28, 28), Color.FromArgb(127, 29, 29)),
            _ => (Color.FromArgb(96, 165, 250), Color.FromArgb(124, 58, 237)),
        };

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            Theme.DrawLogo(g, new RectangleF(1, 0, 30, 32), top, bottom, Color.White);
        }

        icon = Icon.FromHandle(bmp.GetHicon());
        Cache[state] = icon;
        return icon;
    }
}
