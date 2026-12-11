namespace TalkDrop.App.Ui;

internal static class AppIcon
{
    private static readonly Lazy<Icon> WindowLazy = new(() =>
    {
        using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream("TalkDrop.App.talkdrop.ico");
        return stream is not null ? new Icon(stream) : TrayIcons.For(TrayState.Ready);
    });

    public static Icon Window => WindowLazy.Value;
}
