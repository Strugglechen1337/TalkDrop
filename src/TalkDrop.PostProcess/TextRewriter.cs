using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TalkDrop.Core;
using TalkDrop.Core.Config;
using TalkDrop.Core.Net;
using TalkDrop.Core.Security;

namespace TalkDrop.PostProcess;

/// <param name="Source">Provider and model for the log, e.g. "openai/gpt-5.4-mini"; empty if no model was asked.</param>
/// <param name="Usage">Token counts for the log, empty if the server sent none.</param>
public sealed record RewriteResult(string Text, string Source = "", string Usage = "")
{
    /// <summary>For the log: who did the work and how much. Never contains any text.</summary>
    public string LogInfo => Usage.Length == 0 ? Source : $"{Source}, {Usage}";
}

/// <summary>
/// Optional LLM rewrite of a transcript into a dictation style (ticket entry, e-mail, bullet points, custom).
/// Uses OpenAI chat completions, Gemini generateContent or Claude messages with the API key of that provider.
/// </summary>
public static class TextRewriter
{
    // Claude counts its thinking towards this limit as well, so it has to be well above the text length.
    private const int ClaudeMaxTokens = 16000;

    /// <summary>A connection used within this time is still open, see <see cref="Http"/>.</summary>
    private static readonly TimeSpan StillWarm = TimeSpan.FromSeconds(60);

    private static readonly ConcurrentDictionary<string, long> LastUse = new();

    /// <summary>Models that rejected the request to think less; they are not asked again until the next start.</summary>
    private static readonly ConcurrentDictionary<string, bool> KeepsThinking = new();

    private const string BaseRules =
        "Du bekommst einen diktierten Text (Spracherkennung, kann Erkennungsfehler enthalten). " +
        "Gib ausschließlich das Ergebnis zurück – keine Einleitung, keine Erklärungen, kein Markdown-Codeblock. " +
        "Erfinde keine Fakten, Namen, Zahlen oder Ergebnisse. Behalte englische Fachbegriffe bei. Antworte in der Sprache des Diktats.";

    public static string PromptFor(PostProcessSettings settings) => settings.Style switch
    {
        DictationStyles.Corrected =>
            "Korrigiere den Text nur minimal: Rechtschreibung, Grammatik, Zeichensetzung und Groß-/Kleinschreibung. " +
            "Entferne Füllwörter (äh, ähm, also, halt, quasi, sozusagen), Stotterer, Wortwiederholungen und Selbstkorrekturen " +
            "(bei „nein, ich meine …“ gilt die korrigierte Aussage). Korrigiere offensichtlich falsch erkannte Wörter, " +
            "besonders Fachbegriffe, anhand des Zusammenhangs. Behalte Wortwahl, Satzbau, Reihenfolge, Tonfall und Länge bei – " +
            "nicht umformulieren, nicht zusammenfassen, nichts ergänzen. Zeilenumbrüche und Aufzählungen bleiben erhalten.",
        DictationStyles.Prose =>
            "Formuliere den Text als sauberen, zusammenhängenden Fließtext ohne Spiegelstriche, Aufzählungszeichen oder Stichpunkt-Formatierung. " +
            "Verbinde einzelne Stichpunkte oder kurze Notizen flüssig zu vollständigen Sätzen, entferne Füllwörter und korrigiere Rechtschreibung und Grammatik. " +
            "Keine E-Mail-Anrede, keine Grußformel, keine Überschriften.",
        DictationStyles.Ticket =>
            "Formuliere daraus einen sachlichen Ticket-Eintrag für ein IT-Ticketsystem: kurze, präzise Sätze im Perfekt oder Präsens, " +
            "keine Anrede, keine Ich-Form-Floskeln. Wenn sinnvoll gegliedert in 'Problem:', 'Durchgeführte Schritte:' und 'Ergebnis/Nächste Schritte:'.",
        DictationStyles.Mail =>
            "Formuliere daraus eine freundliche, professionelle E-Mail mit passender Anrede und Grußformel. " +
            "Ist kein Empfänger genannt, nutze 'Hallo zusammen,'. Keine Betreffzeile.",
        DictationStyles.Bullets =>
            "Fasse den Inhalt als knappe Stichpunkte zusammen, jede Zeile beginnt mit '- '. Keine Einleitung.",
        DictationStyles.Custom => settings.CustomPrompt,
        _ => string.Empty,
    };

    /// <summary>
    /// Opens the connection to the provider while the user is still speaking, so the rewrite does not have to
    /// wait for proxy and TLS. Sends neither key nor text. Never throws: it is only a head start.
    /// </summary>
    public static async Task WarmUpAsync(PostProcessSettings settings, ISecretProvider secrets, CancellationToken ct, HttpClient? http = null)
    {
        try
        {
            if (settings.Style == DictationStyles.Normal || string.IsNullOrWhiteSpace(secrets.Get(settings.Provider)))
            {
                return;
            }

            var root = new Uri(new Uri(EndpointFor(settings)), "/");
            if (LastUse.TryGetValue(root.Authority, out var last) && Stopwatch.GetElapsedTime(last) < StillWarm)
            {
                return;
            }

            LastUse[root.Authority] = Stopwatch.GetTimestamp();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            var sw = Stopwatch.StartNew();
            using var request = new HttpRequestMessage(HttpMethod.Head, root);
            using var response = await (http ?? Http.Shared).SendAsync(request, timeout.Token).ConfigureAwait(false);
            Log.Info($"Connection to {root.Host} ready in {sw.ElapsedMilliseconds} ms");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or UriFormatException or InvalidOperationException or NotSupportedException)
        {
            Log.Info($"Connection could not be prepared: {ex.GetType().Name}");
        }
    }

    private static string EndpointFor(PostProcessSettings settings) => settings.Provider switch
    {
        EngineIds.Gemini => $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(settings.GeminiModel)}:generateContent",
        EngineIds.Claude => settings.ClaudeEndpoint,
        _ => settings.OpenAiEndpoint,
    };

    public static async Task<RewriteResult> RewriteAsync(
        string text,
        PostProcessSettings settings,
        ISecretProvider secrets,
        CancellationToken ct,
        IReadOnlyList<string>? vocabulary = null,
        HttpClient? http = null)
    {
        var instruction = PromptFor(settings);
        if (settings.Style == DictationStyles.Normal || string.IsNullOrWhiteSpace(instruction) || string.IsNullOrWhiteSpace(text))
        {
            return new RewriteResult(text);
        }

        var key = secrets.Get(settings.Provider);
        if (string.IsNullOrWhiteSpace(key))
        {
            var providerName = settings.Provider switch
            {
                EngineIds.Gemini => "Gemini",
                EngineIds.Claude => "Claude",
                _ => "OpenAI",
            };
            throw new InvalidOperationException(
                $"Für den Stil „{DictationStyles.Label(settings.Style)}“ fehlt ein {providerName}-API-Key.");
        }

        var system = BaseRules + " " + instruction;
        if (vocabulary is { Count: > 0 })
        {
            system += " Korrekte Schreibweise von Fachbegriffen: " + string.Join(", ", vocabulary) + ".";
        }

        http ??= Http.Shared;
        var (name, model, payload, headers) = settings.Provider switch
        {
            EngineIds.Gemini => ("Gemini", settings.GeminiModel, GeminiPayload(system, text), new[] { ("x-goog-api-key", key) }),
            EngineIds.Claude => ("Claude", settings.ClaudeModel, ClaudePayload(system, text, settings.ClaudeModel),
                [("x-api-key", key), ("anthropic-version", "2023-06-01")]),
            _ => ("OpenAI", settings.OpenAiModel, OpenAiPayload(system, text, settings.OpenAiModel), [("Authorization", "Bearer " + key)]),
        };

        var source = $"{settings.Provider}/{model}";
        var url = EndpointFor(settings);

        // A light edit needs no long thinking, which only adds seconds. The own prompt may ask for more, so it stays as it is.
        var thinkLess = settings.Style != DictationStyles.Custom && !KeepsThinking.ContainsKey(source) && ThinkLess(settings.Provider, payload);
        var (status, body) = await PostAsync(http, url, payload, headers, ct).ConfigureAwait(false);
        if (status == HttpStatusCode.BadRequest && thinkLess)
        {
            ThinkAsUsual(settings.Provider, payload);
            (status, body) = await PostAsync(http, url, payload, headers, ct).ConfigureAwait(false);
            if (IsSuccess(status))
            {
                KeepsThinking[source] = true;
            }
        }

        if (!IsSuccess(status))
        {
            throw new InvalidOperationException($"{name} HTTP {(int)status}: {ErrorMessage(body)}");
        }

        var result = settings.Provider switch
        {
            EngineIds.Gemini => ParseGeminiResponse(body),
            EngineIds.Claude => ParseClaudeResponse(body),
            _ => ParseOpenAiResponse(body),
        };

        return new RewriteResult(string.IsNullOrWhiteSpace(result) ? text : StripFences(result.Trim()), source, ReadUsage(settings.Provider, body));
    }

    private static bool IsSuccess(HttpStatusCode status) => (int)status is >= 200 and < 300;

    private static async Task<(HttpStatusCode Status, string Body)> PostAsync(
        HttpClient http, string url, JsonObject payload, (string Name, string Value)[] headers, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        foreach (var (name, value) in headers)
        {
            request.Headers.Add(name, value);
        }

        using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        LastUse[request.RequestUri!.Authority] = Stopwatch.GetTimestamp();
        return (response.StatusCode, body);
    }

    /// <summary>Gemini and Claude think before answering unless told otherwise. OpenAI's default model does not.</summary>
    private static bool ThinkLess(string provider, JsonObject payload)
    {
        switch (provider)
        {
            case EngineIds.Gemini:
                payload["generationConfig"] = new JsonObject { ["thinkingConfig"] = new JsonObject { ["thinkingLevel"] = "low" } };
                return true;
            case EngineIds.Claude:
                payload["thinking"] = new JsonObject { ["type"] = "disabled" };
                return true;
            default:
                return false;
        }
    }

    private static void ThinkAsUsual(string provider, JsonObject payload) =>
        payload.Remove(provider == EngineIds.Gemini ? "generationConfig" : "thinking");

    /// <summary>Token counts for the log. They show whether a slow answer was long, or thought about for long.</summary>
    public static string ReadUsage(string provider, string body)
    {
        try
        {
            var root = JsonNode.Parse(body);
            var (output, thinking) = provider switch
            {
                // Gemini counts thinking separately, the others include it in the output.
                EngineIds.Gemini => (root?["usageMetadata"]?["candidatesTokenCount"], root?["usageMetadata"]?["thoughtsTokenCount"]),
                EngineIds.Claude => (root?["usage"]?["output_tokens"], root?["usage"]?["output_tokens_details"]?["thinking_tokens"]),
                _ => (root?["usage"]?["completion_tokens"], root?["usage"]?["completion_tokens_details"]?["reasoning_tokens"]),
            };
            if (output is null)
            {
                return string.Empty;
            }

            var thought = thinking?.GetValue<long>() ?? 0;
            var total = output.GetValue<long>() + (provider == EngineIds.Gemini ? thought : 0);
            return $"{total} tokens ({thought} thinking)";
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return string.Empty;
        }
    }

    private static JsonObject OpenAiPayload(string system, string text, string model) => new()
    {
        ["model"] = model,
        ["messages"] = new JsonArray(
            new JsonObject { ["role"] = "system", ["content"] = system },
            new JsonObject { ["role"] = "user", ["content"] = text }),
    };

    private static JsonObject GeminiPayload(string system, string text) => new()
    {
        ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = system }) },
        ["contents"] = new JsonArray(new JsonObject
        {
            ["role"] = "user",
            ["parts"] = new JsonArray(new JsonObject { ["text"] = text }),
        }),
    };

    private static JsonObject ClaudePayload(string system, string text, string model) => new()
    {
        ["model"] = model,
        ["max_tokens"] = ClaudeMaxTokens,
        ["system"] = system,
        ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = text }),
    };

    public static string ParseOpenAiResponse(string body)
    {
        using var doc = JsonDocument.Parse(body);
        var choice = doc.RootElement.GetProperty("choices")[0];
        EnsureComplete("OpenAI", choice, "finish_reason", "stop");
        return choice.GetProperty("message").GetProperty("content").GetString() ?? string.Empty;
    }

    /// <summary>
    /// Rejects answers that ended early (length limit, content filter, refusal). They would otherwise
    /// replace the user's text with half of it. A missing reason is accepted (compatible servers).
    /// </summary>
    private static void EnsureComplete(string provider, JsonElement element, string property, params string[] complete)
    {
        if (element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String &&
            value.GetString() is { Length: > 0 } reason && !complete.Contains(reason))
        {
            throw new InvalidOperationException($"Die Antwort von {provider} ist unvollständig ({reason}) und wurde verworfen.");
        }
    }

    public static string ParseGeminiResponse(string body)
    {
        using var doc = JsonDocument.Parse(body);
        var sb = new StringBuilder();
        if (doc.RootElement.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0)
        {
            EnsureComplete("Gemini", candidates[0], "finishReason", "STOP");
            if (candidates[0].TryGetProperty("content", out var content) && content.TryGetProperty("parts", out var parts))
            {
                foreach (var part in parts.EnumerateArray())
                {
                    if (part.TryGetProperty("text", out var t))
                    {
                        sb.Append(t.GetString());
                    }
                }
            }
        }

        return sb.ToString();
    }

    public static string ParseClaudeResponse(string body)
    {
        using var doc = JsonDocument.Parse(body);
        EnsureComplete("Claude", doc.RootElement, "stop_reason", "end_turn", "stop_sequence");
        var sb = new StringBuilder();
        if (doc.RootElement.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
        {
            foreach (var block in content.EnumerateArray())
            {
                if (block.TryGetProperty("type", out var type) && type.GetString() == "text"
                    && block.TryGetProperty("text", out var t))
                {
                    sb.Append(t.GetString());
                }
            }
        }

        return sb.ToString();
    }

    private static string StripFences(string text)
    {
        if (text.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewline = text.IndexOf('\n');
            var last = text.LastIndexOf("```", StringComparison.Ordinal);
            if (firstNewline > 0 && last > firstNewline)
            {
                return text[(firstNewline + 1)..last].Trim();
            }
        }

        return text;
    }

    private static string ErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object &&
                error.TryGetProperty("message", out var message))
            {
                return message.GetString() ?? body;
            }
        }
        catch (JsonException)
        {
        }

        return body.Length > 300 ? body[..300] + " …" : body;
    }
}
