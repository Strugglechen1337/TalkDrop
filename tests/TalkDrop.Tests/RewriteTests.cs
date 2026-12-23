using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using TalkDrop.Core.Config;
using TalkDrop.Core.Security;
using TalkDrop.PostProcess;

namespace TalkDrop.Tests;

/// <summary>Requests of the style rewrite, answered by a fake server.</summary>
public class RewriteTests
{
    private const string OpenAiAnswer =
        """{"choices":[{"finish_reason":"stop","message":{"content":"Hallo."}}],"usage":{"completion_tokens":7,"completion_tokens_details":{"reasoning_tokens":0}}}""";

    private const string GeminiAnswer =
        """{"candidates":[{"finishReason":"STOP","content":{"parts":[{"text":"Hallo."}]}}],"usageMetadata":{"candidatesTokenCount":7,"thoughtsTokenCount":40}}""";

    private const string ClaudeAnswer =
        """{"stop_reason":"end_turn","content":[{"type":"text","text":"Hallo."}],"usage":{"output_tokens":47,"output_tokens_details":{"thinking_tokens":40}}}""";

    [Fact]
    public async Task OpenAi_SendsKeyAndText_AndNamesModelInLog()
    {
        var server = new FakeServer(_ => (HttpStatusCode.OK, OpenAiAnswer));
        var result = await Rewrite(server, Settings(EngineIds.OpenAi, "gpt-test"));

        Assert.Equal("Hallo.", result.Text);
        Assert.Equal("openai/gpt-test, 7 tokens (0 thinking)", result.LogInfo);
        var request = Assert.Single(server.Requests);
        Assert.Equal("Bearer geheim", request.Headers["Authorization"]);
        Assert.Equal("gpt-test", (string?)request.Json!["model"]);
        Assert.Equal("system", (string?)request.Json["messages"]![0]!["role"]);
        Assert.Equal("äh hallo", (string?)request.Json["messages"]![1]!["content"]);
        Assert.Equal(2, request.Json.Count); // nothing that a compatible server might not know
    }

    [Fact]
    public async Task Gemini_ThinksLess()
    {
        var server = new FakeServer(_ => (HttpStatusCode.OK, GeminiAnswer));
        var result = await Rewrite(server, Settings(EngineIds.Gemini, "gemini-test"));

        Assert.Equal("Hallo.", result.Text);
        Assert.Equal("gemini/gemini-test, 47 tokens (40 thinking)", result.LogInfo);
        var request = Assert.Single(server.Requests);
        Assert.Equal("geheim", request.Headers["x-goog-api-key"]);
        Assert.EndsWith("/models/gemini-test:generateContent", request.Uri.AbsolutePath);
        Assert.Equal("low", (string?)request.Json!["generationConfig"]!["thinkingConfig"]!["thinkingLevel"]);
        Assert.Equal("äh hallo", (string?)request.Json["contents"]![0]!["parts"]![0]!["text"]);
    }

    [Fact]
    public async Task Claude_DoesNotThink()
    {
        var server = new FakeServer(_ => (HttpStatusCode.OK, ClaudeAnswer));
        var result = await Rewrite(server, Settings(EngineIds.Claude, "claude-test"));

        Assert.Equal("Hallo.", result.Text);
        Assert.Equal("claude/claude-test, 47 tokens (40 thinking)", result.LogInfo);
        var request = Assert.Single(server.Requests);
        Assert.Equal("geheim", request.Headers["x-api-key"]);
        Assert.Equal("2023-06-01", request.Headers["anthropic-version"]);
        Assert.Equal("disabled", (string?)request.Json!["thinking"]!["type"]);
    }

    [Theory]
    [InlineData(EngineIds.Gemini, "generationConfig", GeminiAnswer)]
    [InlineData(EngineIds.Claude, "thinking", ClaudeAnswer)]
    public async Task CustomPrompt_KeepsThinking(string provider, string field, string answer)
    {
        var server = new FakeServer(_ => (HttpStatusCode.OK, answer));
        var settings = Settings(provider, "custom-test").WithStyle(DictationStyles.Custom);
        await Rewrite(server, settings);

        Assert.False(Assert.Single(server.Requests).Json!.ContainsKey(field));
    }

    [Theory]
    [InlineData(EngineIds.Gemini, "generationConfig", GeminiAnswer)]
    [InlineData(EngineIds.Claude, "thinking", ClaudeAnswer)]
    public async Task ModelThatMustThink_IsAskedAgainOnce_AndRemembered(string provider, string field, string answer)
    {
        var server = new FakeServer(r => r.Json!.ContainsKey(field)
            ? (HttpStatusCode.BadRequest, """{"error":{"message":"not supported"}}""")
            : (HttpStatusCode.OK, answer));
        var settings = Settings(provider, "must-think");

        Assert.Equal("Hallo.", (await Rewrite(server, settings)).Text);
        Assert.Equal(2, server.Requests.Count);

        Assert.Equal("Hallo.", (await Rewrite(server, settings)).Text);
        Assert.Equal(3, server.Requests.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, 2)]
    [InlineData(HttpStatusCode.Unauthorized, 1)]
    [InlineData(HttpStatusCode.TooManyRequests, 1)]
    public async Task Error_IsReported(HttpStatusCode status, int requests)
    {
        var server = new FakeServer(_ => (status, """{"error":{"message":"kaputt"}}"""));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Rewrite(server, Settings(EngineIds.Claude, "error-test")));

        Assert.Equal($"Claude HTTP {(int)status}: kaputt", ex.Message);
        Assert.Equal(requests, server.Requests.Count);
    }

    [Theory]
    [InlineData("""{"choices":[]}""")]
    [InlineData("""{"usage":{"completion_tokens":"viele"}}""")]
    [InlineData("""{"usage":5}""")]
    [InlineData("kein JSON")]
    public void Usage_MissingOrStrange_IsLeftOut(string body) =>
        Assert.Equal("", TextRewriter.ReadUsage(EngineIds.OpenAi, body));

    [Fact]
    public async Task WarmUp_SendsNeitherKeyNorText_AndOnlyOnce()
    {
        var server = new FakeServer(_ => (HttpStatusCode.NotFound, ""));
        var settings = Settings(EngineIds.OpenAi, "gpt-test");
        settings.OpenAiEndpoint = "https://warm-up.test/v1/chat/completions";
        using var http = new HttpClient(server);

        await TextRewriter.WarmUpAsync(settings, new OneSecret("geheim"), CancellationToken.None, http);
        await TextRewriter.WarmUpAsync(settings, new OneSecret("geheim"), CancellationToken.None, http);

        var request = Assert.Single(server.Requests);
        Assert.Equal("https://warm-up.test/", request.Uri.ToString());
        Assert.Empty(request.Headers);
        Assert.Null(request.Json);
    }

    [Theory]
    [InlineData(DictationStyles.Normal, "geheim", "https://no-warm-up.test/chat")]
    [InlineData(DictationStyles.Corrected, null, "https://no-warm-up.test/chat")]
    [InlineData(DictationStyles.Corrected, "geheim", "keine Adresse")]
    public async Task WarmUp_WithoutNeed_DoesNothing(string style, string? key, string endpoint)
    {
        var server = new FakeServer(_ => (HttpStatusCode.OK, ""));
        var settings = Settings(EngineIds.OpenAi, "gpt-test").WithStyle(style);
        settings.OpenAiEndpoint = endpoint;
        using var http = new HttpClient(server);

        await TextRewriter.WarmUpAsync(settings, new OneSecret(key), CancellationToken.None, http);

        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task WarmUp_Offline_DoesNotThrow()
    {
        var server = new FakeServer(_ => throw new HttpRequestException("offline"));
        var settings = Settings(EngineIds.OpenAi, "gpt-test");
        settings.OpenAiEndpoint = "https://offline.test/chat";
        using var http = new HttpClient(server);

        await TextRewriter.WarmUpAsync(settings, new OneSecret("geheim"), CancellationToken.None, http);

        Assert.Single(server.Requests);
    }

    private static PostProcessSettings Settings(string provider, string model) => new()
    {
        Style = DictationStyles.Corrected,
        Provider = provider,
        OpenAiModel = model,
        GeminiModel = model,
        ClaudeModel = model,
    };

    private static async Task<RewriteResult> Rewrite(FakeServer server, PostProcessSettings settings)
    {
        using var http = new HttpClient(server, disposeHandler: false);
        return await TextRewriter.RewriteAsync("äh hallo", settings, new OneSecret("geheim"), CancellationToken.None, http: http);
    }

    private sealed class OneSecret(string? value) : ISecretProvider
    {
        public string? Get(string name) => value;
    }

    private sealed record Seen(Uri Uri, Dictionary<string, string> Headers, JsonObject? Json);

    private sealed class FakeServer(Func<Seen, (HttpStatusCode, string)> answer) : HttpMessageHandler
    {
        public List<Seen> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var json = request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync(ct)) as JsonObject;
            var seen = new Seen(request.RequestUri!, request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value)), json);
            Requests.Add(seen);
            var (status, body) = answer(seen);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
