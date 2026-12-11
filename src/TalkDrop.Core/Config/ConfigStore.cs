using System.Text.Json;

namespace TalkDrop.Core.Config;

public static class ConfigStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
    };

    public static AppConfig Load()
    {
        var path = AppPaths.ConfigFile;
        if (!File.Exists(path))
        {
            var fresh = new AppConfig();
            Save(fresh);
            Log.Info($"Created default config at {path}");
            return fresh;
        }

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<AppConfig>(json, Options) ?? new AppConfig();
        }
        catch (Exception ex)
        {
            Log.Error($"Config {path} unreadable, using defaults", ex);
            return new AppConfig();
        }
    }

    public static void Save(AppConfig config)
    {
        var path = AppPaths.ConfigFile;
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(config, Options));
        File.Move(tmp, path, overwrite: true);
    }
}
