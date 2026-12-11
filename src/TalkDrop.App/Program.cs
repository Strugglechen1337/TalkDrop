using TalkDrop.Core;

namespace TalkDrop.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Single instance per user session
        using var mutex = new Mutex(initiallyOwned: true, @"Local\TalkDrop.SingleInstance", out var isNew);
        if (!isNew)
        {
            MessageBox.Show("TalkDrop läuft bereits (siehe Infobereich der Taskleiste).", "TalkDrop",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        Application.ThreadException += (_, e) => Log.Error("Unhandled UI exception", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("Unhandled exception", e.ExceptionObject as Exception);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        ApplicationConfiguration.Initialize();

        // Async continuations and hook events must come back to this STA UI thread.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

        Application.Run(new TrayApplicationContext());
    }
}
