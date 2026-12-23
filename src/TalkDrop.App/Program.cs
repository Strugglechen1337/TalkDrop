using TalkDrop.App.Ui;
using TalkDrop.Core;

namespace TalkDrop.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.ThreadException += (_, e) => Log.Error("Unhandled UI exception", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("Unhandled exception", e.ExceptionObject as Exception);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        ApplicationConfiguration.Initialize();

        // Async continuations and hook events must come back to this STA UI thread.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

        // Renders the real UI with demo data into PNGs (used by CI for the README screenshots).
        if (args.Length >= 2 && args[0] == "--screenshots")
        {
            Theme.Initialize(args.Length >= 3 ? args[2] : "light");
            if (args.Length >= 4)
            {
                Dpi.Simulate(float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture));
            }

            return ScreenshotRenderer.Render(args[1]);
        }

        // When launched by the self-updater, wait for the previous instance to release the mutex.
        AppUpdater.WaitForPreviousProcess(args);

        // Single instance per user session
        using var mutex = new Mutex(initiallyOwned: true, @"Local\TalkDrop.SingleInstance", out var isNew);
        if (!isNew)
        {
            MessageBox.Show("TalkDrop läuft bereits (siehe Infobereich der Taskleiste).", "TalkDrop",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 1;
        }

        AppUpdater.CleanupOldFiles();

        var firstRun = !File.Exists(AppPaths.ConfigFile);
        var config = TalkDrop.Core.Config.ConfigStore.Load();
        Theme.Initialize(config.Ui.Theme);
        Application.Run(new TrayApplicationContext(config, firstRun));
        return 0;
    }
}
