using System.Net;

namespace TalkDrop.Core.Net;

/// <summary>
/// One shared HttpClient that uses the Windows system proxy with the logged-on user's
/// credentials, so cloud calls pass through corporate proxies.
/// </summary>
public static class Http
{
    private static readonly Lazy<HttpClient> SharedLazy = new(() =>
    {
        var handler = new HttpClientHandler
        {
            UseProxy = true,
            DefaultProxyCredentials = CredentialCache.DefaultCredentials,
            AutomaticDecompression = DecompressionMethods.All,
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(120) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TalkDrop/0.1");
        return client;
    });

    public static HttpClient Shared => SharedLazy.Value;
}
