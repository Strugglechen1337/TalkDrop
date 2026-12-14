namespace TalkDrop.Core;

/// <summary>
/// Resolves where TalkDrop keeps its files. Portable mode: a config.json next to the EXE wins.
/// Otherwise everything lives under %LOCALAPPDATA%\TalkDrop. No admin rights required either way.
/// </summary>
public static class AppPaths
{
    private static readonly Lazy<string> BaseDirLazy = new(ResolveBaseDir);

    public static string BaseDir => BaseDirLazy.Value;

    private static string ExeDir =>
        Path.GetDirectoryName(Environment.ProcessPath) is { Length: > 0 } dir
            ? dir
            : AppContext.BaseDirectory;

    public static bool IsPortable => string.Equals(
        Path.GetFullPath(BaseDir).TrimEnd('\\'),
        Path.GetFullPath(ExeDir).TrimEnd('\\'),
        StringComparison.OrdinalIgnoreCase);

    public static string ConfigFile => Path.Combine(BaseDir, "config.json");

    public static string SecretsFile => Path.Combine(BaseDir, "secrets.json");

    public static string LogDir => Path.Combine(BaseDir, "logs");

    public static string ModelDir => Path.Combine(BaseDir, "models");

    private static string ResolveBaseDir()
    {
        var exeDir = ExeDir;
        if (File.Exists(Path.Combine(exeDir, "config.json")))
        {
            return exeDir;
        }

        var local = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TalkDrop");
        Directory.CreateDirectory(local);
        return local;
    }
}
