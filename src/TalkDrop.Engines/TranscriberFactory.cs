using System.Text.Json;
using TalkDrop.Core.Abstractions;
using TalkDrop.Core.Config;
using TalkDrop.Core.Net;
using TalkDrop.Core.Security;

namespace TalkDrop.Engines;

public static class TranscriberFactory
{
    public static ITranscriber Create(AppConfig config, ISecretProvider secrets)
    {
        switch (config.Engine.Trim().ToLowerInvariant())
        {
            case EngineIds.OpenAi:
                return new OpenAiTranscriber(Http.Shared, config.OpenAi, RequireKey(secrets, EngineIds.OpenAi, "OpenAI"));
            case EngineIds.Gemini:
                return new GeminiTranscriber(Http.Shared, config.Gemini, RequireKey(secrets, EngineIds.Gemini, "Gemini"));
            case EngineIds.Local:
                throw new TranscriptionException("Die lokale Engine (whisper.cpp) folgt in Phase 2. Bitte OpenAI oder Gemini wählen.");
            case EngineIds.Npu:
                throw new TranscriptionException("Die NPU-Engine folgt in Phase 3.");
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
