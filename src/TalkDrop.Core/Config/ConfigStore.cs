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
            var config = JsonSerializer.Deserialize<AppConfig>(json, Options) ?? new AppConfig();
            if (Migrate(config))
            {
                Save(config);
            }

            return config;
        }
        catch (Exception ex)
        {
            Log.Error($"Config {path} unreadable, using defaults", ex);
            return new AppConfig();
        }
    }

    public static bool Migrate(AppConfig config)
    {
        var model = config.PostProcess.OpenAiModel;
        if (string.Equals(model, "gpt-5-mini", StringComparison.OrdinalIgnoreCase)
            || model.StartsWith("gpt-5-mini-", StringComparison.OrdinalIgnoreCase))
        {
            Log.Info($"Migrating deprecated PostProcess OpenAI model '{model}' -> '{PostProcessSettings.DefaultOpenAiModel}'");
            config.PostProcess.OpenAiModel = PostProcessSettings.DefaultOpenAiModel;
            return true;
        }

        return false;
    }

    public static void Save(AppConfig config)
    {
        var path = AppPaths.ConfigFile;
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(config, Options));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Exports settings (without DPAPI secrets) to a user-chosen JSON file.</summary>
    public static void ExportTo(AppConfig config, string filePath)
    {
        File.WriteAllText(filePath, JsonSerializer.Serialize(config, Options));
        Log.Info($"Exported config to {filePath}");
    }

    /// <summary>Imports settings from a JSON file and applies config migrations.</summary>
    public static AppConfig ImportFrom(string filePath)
    {
        var json = File.ReadAllText(filePath);
        var config = JsonSerializer.Deserialize<AppConfig>(json, Options)
                     ?? throw new InvalidOperationException("Die Datei enthält keine gültige TalkDrop-Konfiguration.");
        Migrate(config);
        return config;
    }
}
