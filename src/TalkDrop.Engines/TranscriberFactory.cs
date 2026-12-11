using System.Text.Json;
using TalkDrop.Core.Abstractions;
using TalkDrop.Core.Config;
using TalkDrop.Core.Net;
using TalkDrop.Core.Security;
using TalkDrop.Engines.Npu;

namespace TalkDrop.Engines;

public static class TranscriberFactory
{
    private static readonly object NpuSync = new();
    private static QnnWhisperTranscriber? _npu;

    /// <summary>Loads (once) and caches the NPU engine; loading the context binaries takes seconds.</summary>
    public static QnnWhisperTranscriber GetNpu(NpuSettings settings)
    {
        var dir = NpuModelStore.ResolveDirectory(settings);
        lock (NpuSync)
        {
            if (_npu is not null && string.Equals(_npu.ModelDirectory, dir, StringComparison.OrdinalIgnoreCase))
            {
                return _npu;
            }

            _npu?.Dispose();
            _npu = null;
            _npu = QnnWhisperTranscriber.Load(dir, settings);
            return _npu;
        }
    }

    public static QnnWhisperTranscriber? LoadedNpu
    {
        get
        {
            lock (NpuSync)
            {
                return _npu;
            }
        }
    }

    public static void ReleaseNpu()
    {
        lock (NpuSync)
        {
            _npu?.Dispose();
            _npu = null;
        }
    }

    public static ITranscriber Create(AppConfig config, ISecretProvider secrets)
    {
        switch (config.Engine.Trim().ToLowerInvariant())
        {
            case EngineIds.OpenAi:
                return new OpenAiTranscriber(Http.Shared, config.OpenAi, RequireKey(secrets, EngineIds.OpenAi, "OpenAI"));
            case EngineIds.Gemini:
                return new GeminiTranscriber(Http.Shared, config.Gemini, RequireKey(secrets, EngineIds.Gemini, "Gemini"));
            case EngineIds.Npu:
                return GetNpu(config.Npu);
            case EngineIds.Local:
                throw new TranscriptionException("Die CPU-Engine (whisper.cpp) ist nicht umgesetzt. Bitte NPU, OpenAI oder Gemini wählen.");
            default:
                throw new TranscriptionException($"Unbekannte Engine '{config.Engine}'.");
        }
    }

    private static string RequireKey(ISecretProvider secrets, string name, string display)
    {
        var key = secrets.Get(name);
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new TranscriptionException($"Kein {display}-API-Key hinterlegt. Tray-Menü → Einstellungen.");
        }

        return key;
    }
}

public sealed class TranscriptionException : Exception
{
    public TranscriptionException(string message) : base(message)
    {
    }
}

internal static class ApiError
{
    /// <summary>Pulls error.message out of an OpenAI/Google error body; falls back to a short raw snippet.</summary>
    public static string Extract(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var error))
            {
                if (error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var message))
                {
                    return message.GetString() ?? body;
                }

                if (error.ValueKind == JsonValueKind.String)
                {
                    return error.GetString() ?? body;
                }
            }
        }
        catch (JsonException)
        {
            // not JSON
        }

        return body.Length > 300 ? body[..300] + " …" : body;
    }
}
