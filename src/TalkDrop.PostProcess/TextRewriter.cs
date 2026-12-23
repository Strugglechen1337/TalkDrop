using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using TalkDrop.Core.Config;
using TalkDrop.Core.Net;
using TalkDrop.Core.Security;

namespace TalkDrop.PostProcess;

/// <summary>
/// Optional LLM rewrite of a transcript into a dictation style (ticket entry, e-mail, bullet points, custom).
/// Uses OpenAI chat completions or Gemini generateContent with the API key of that engine.
/// </summary>
public static class TextRewriter
{
    // Claude counts its thinking towards this limit as well, so it has to be well above the text length.
    private const int ClaudeMaxTokens = 16000;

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

    public static async Task<string> RewriteAsync(
        string text,
        PostProcessSettings settings,
        ISecretProvider secrets,
        CancellationToken ct,
        IReadOnlyList<string>? vocabulary = null)
    {
        var instruction = PromptFor(settings);
        if (settings.Style == DictationStyles.Normal || string.IsNullOrWhiteSpace(instruction) || string.IsNullOrWhiteSpace(text))
        {
            return text;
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

        var result = settings.Provider switch
        {
            EngineIds.Gemini => await GeminiAsync(system, text, settings.GeminiModel, key, ct).ConfigureAwait(false),
            EngineIds.Claude => await ClaudeAsync(system, text, settings, key, ct).ConfigureAwait(false),
            _ => await OpenAiAsync(system, text, settings, key, ct).ConfigureAwait(false),
        };

        return string.IsNullOrWhiteSpace(result) ? text : StripFences(result.Trim());
    }

    private static async Task<string> OpenAiAsync(string system, string text, PostProcessSettings settings, string key, CancellationToken ct)
    {
        var payload = new
        {
            model = settings.OpenAiModel,
            messages = new object[]
            {
                new { role = "system", content = system },
                new { role = "user", content = text },
            },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, settings.OpenAiEndpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);

        using var response = await Http.Shared.SendAsync(request, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"OpenAI HTTP {(int)response.StatusCode}: {ErrorMessage(body)}");
        }

        return ParseOpenAiResponse(body);
    }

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

    private static async Task<string> GeminiAsync(string system, string text, string model, string key, CancellationToken ct)
    {
        var payload = new
        {
            systemInstruction = new { parts = new[] { new { text = system } } },
            contents = new[] { new { role = "user", parts = new[] { new { text } } } },
        };

        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("x-goog-api-key", key);

        using var response = await Http.Shared.SendAsync(request, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Gemini HTTP {(int)response.StatusCode}: {ErrorMessage(body)}");
        }

        return ParseGeminiResponse(body);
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

    private static async Task<string> ClaudeAsync(string system, string text, PostProcessSettings settings, string key, CancellationToken ct)
    {
        var payload = new
        {
            model = settings.ClaudeModel,
            max_tokens = ClaudeMaxTokens,
            system,
            messages = new object[]
            {
                new { role = "user", content = text },
            },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, settings.ClaudeEndpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("x-api-key", key);
        request.Headers.Add("anthropic-version", "2023-06-01");

        using var response = await Http.Shared.SendAsync(request, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Claude HTTP {(int)response.StatusCode}: {ErrorMessage(body)}");
        }

        return ParseClaudeResponse(body);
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
