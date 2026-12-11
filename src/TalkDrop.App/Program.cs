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
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApplicationContext());
    }
}
