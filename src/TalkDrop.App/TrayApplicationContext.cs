namespace TalkDrop.App;

/// <summary>
/// Tray-only application shell. Phase 1 wires hotkey, recorder, engine and inserter here.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _trayIcon;

    public TrayApplicationContext()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Einstellungen …", null, (_, _) => { /* TODO Phase 1: settings dialog */ });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Beenden", null, (_, _) => ExitThread());

        _trayIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application, // TODO: own icons per state (ready, recording, transcribing, error)
            Text = "TalkDrop – bereit",
            ContextMenuStrip = menu,
            Visible = true,
        };
    }

    protected override void ExitThreadCore()
    {
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        base.ExitThreadCore();
    }
}
