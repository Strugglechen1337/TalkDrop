using System.Text;

namespace TalkDrop.Core;

/// <summary>
/// Minimal daily-rolling file logger. Never pass secrets or transcript text to it.
/// </summary>
public static class Log
{
    private static readonly object Sync = new();
    private const int KeepDays = 14;

    public static void Info(string message) => Write("INFO ", message, null);

    public static void Warn(string message) => Write("WARN ", message, null);

    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LogDir);
            var file = Path.Combine(AppPaths.LogDir, $"talkdrop-{DateTime.Now:yyyyMMdd}.log");
            var sb = new StringBuilder()
                .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"))
                .Append(' ').Append(level).Append(' ').Append(message);
            if (ex is not null)
            {
                sb.AppendLine().Append(ex);
            }

            sb.AppendLine();
            lock (Sync)
            {
                File.AppendAllText(file, sb.ToString(), Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never crash the app.
        }
    }

    public static void Cleanup()
    {
        try
        {
            if (!Directory.Exists(AppPaths.LogDir))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(AppPaths.LogDir, "talkdrop-*.log"))
            {
                if (File.GetLastWriteTime(file) < DateTime.Now.AddDays(-KeepDays))
                {
                    File.Delete(file);
                }
            }
        }
        catch
        {
            // ignore
        }
    }
}
