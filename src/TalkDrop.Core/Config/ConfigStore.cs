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

    /// <summary>What the user should know about the last <see cref="Load()"/>, or null if all went well.</summary>
    public static string? LoadProblem { get; private set; }

    private static readonly HashSet<string> KnownSections = new(StringComparer.OrdinalIgnoreCase)
    {
        "hotkey", "hotkeys", "engine", "openMode", "postProcess", "insert", "voiceCommands", "vocabulary", "npu", "openai", "gemini",
    };

    public static AppConfig Load() => Load(AppPaths.ConfigFile);

    internal static AppConfig Load(string path)
    {
        LoadProblem = null;
        if (!File.Exists(path))
        {
            var fresh = new AppConfig();
            Save(fresh, path);
            Log.Info($"Created default config at {path}");
            return fresh;
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return Read(path);
            }
            catch (IOException ex) when (attempt < 5)
            {
                // A virus scanner or backup may hold the file for a moment.
                Log.Warn($"Config is locked: {ex.Message}");
                Thread.Sleep(150);
            }
            catch (Exception ex)
            {
                Log.Error($"Config {path} unreadable", ex);
                break;
            }
        }

        // Put the broken file aside first: the next save would overwrite what may still be rescued by hand.
        TryKeepBroken(path);
        try
        {
            var backup = Read(BackupOf(path));
            Save(backup, path);
            LoadProblem = "Die Einstellungsdatei war beschädigt. TalkDrop nutzt den letzten gesicherten Stand.";
            return backup;
        }
        catch (Exception ex)
        {
            Log.Error("No usable config backup, using defaults", ex);
            LoadProblem = "Die Einstellungsdatei war beschädigt. TalkDrop startet mit Standardwerten, die alte Datei liegt als config.broken.json daneben.";
            return new AppConfig();
        }
    }

    private static string BackupOf(string path) => path + ".bak";

    private static AppConfig Read(string path)
    {
        var config = Normalize(JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), Options)
                               ?? throw new JsonException("The file is empty."));
        if (Migrate(config))
        {
            Save(config, path);
        }

        return config;
    }

    private static void TryKeepBroken(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Copy(path, Path.ChangeExtension(path, ".broken.json"), overwrite: true);
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not keep the broken config: {ex.Message}");
        }
    }

    /// <summary>A hand-edited file may contain "ui": null; every section has to exist.</summary>
    private static AppConfig Normalize(AppConfig c)
    {
        c.Hotkeys ??= new();
        c.OpenMode ??= new();
        c.OpenMode.CallApps ??= [];
        c.Ui ??= new();
        c.Insert ??= new();
        c.Insert.TypeInApps ??= [];
        c.VoiceCommands ??= new();
        c.OpenAi ??= new();
        c.Gemini ??= new();
        c.Local ??= new();
        c.Npu ??= new();
        c.Npu.ModelUrls ??= [];
        c.Vocabulary ??= [];
        c.Replacements ??= [];
        c.PostProcess ??= new();
        c.PostProcess.AppStyles ??= [];
        return c;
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

    public static void Save(AppConfig config) => Save(config, AppPaths.ConfigFile);

    internal static void Save(AppConfig config, string path)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(config, Options));
        if (File.Exists(path))
        {
            File.Copy(path, BackupOf(path), overwrite: true);
        }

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
        const string invalid = "Die Datei enthält keine gültige TalkDrop-Konfiguration.";
        var json = File.ReadAllText(filePath);
        using (var document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }))
        {
            // Any other JSON file would "import" as well and silently reset everything to the defaults.
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.EnumerateObject().Any(p => KnownSections.Contains(p.Name)))
            {
                throw new InvalidOperationException(invalid);
            }
        }

        var config = Normalize(JsonSerializer.Deserialize<AppConfig>(json, Options) ?? throw new InvalidOperationException(invalid));
        Migrate(config);
        return config;
    }
}
