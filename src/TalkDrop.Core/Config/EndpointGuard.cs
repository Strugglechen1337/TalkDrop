namespace TalkDrop.Core.Config;

/// <summary>
/// API keys and dictations are sent to the endpoints in the config. An imported settings file could
/// silently redirect them, so changed addresses are reported and only taken over on request.
/// </summary>
public static class EndpointGuard
{
    /// <summary>Addresses in <paramref name="imported"/> that are neither the default nor already in use.</summary>
    public static IReadOnlyList<string> FindChanged(AppConfig imported, AppConfig current)
    {
        var defaults = new AppConfig();
        var changed = new List<string>();
        Check(imported.OpenAi.Endpoint, current.OpenAi.Endpoint, defaults.OpenAi.Endpoint);
        Check(imported.Gemini.Endpoint, current.Gemini.Endpoint, defaults.Gemini.Endpoint);
        Check(imported.PostProcess.OpenAiEndpoint, current.PostProcess.OpenAiEndpoint, defaults.PostProcess.OpenAiEndpoint);
        Check(imported.PostProcess.ClaudeEndpoint, current.PostProcess.ClaudeEndpoint, defaults.PostProcess.ClaudeEndpoint);
        foreach (var url in imported.Npu.ModelUrls.Except(current.Npu.ModelUrls))
        {
            changed.Add(url);
        }

        return changed.Distinct().ToList();

        void Check(string value, string inUse, string standard)
        {
            if (value != inUse && value != standard)
            {
                changed.Add(value);
            }
        }
    }

    /// <summary>Replaces all addresses in <paramref name="imported"/> with the ones already in use.</summary>
    public static void KeepCurrent(AppConfig imported, AppConfig current)
    {
        imported.OpenAi.Endpoint = current.OpenAi.Endpoint;
        imported.Gemini.Endpoint = current.Gemini.Endpoint;
        imported.PostProcess.OpenAiEndpoint = current.PostProcess.OpenAiEndpoint;
        imported.PostProcess.ClaudeEndpoint = current.PostProcess.ClaudeEndpoint;
        imported.Npu.ModelUrls = [.. current.Npu.ModelUrls];
    }
}
