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
        var handler = new SocketsHttpHandler
        {
            UseProxy = true,
            // The connection opened when a recording starts has to survive until the text is ready.
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
            DefaultProxyCredentials = CredentialCache.DefaultCredentials,
            AutomaticDecompression = DecompressionMethods.All,
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(120) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TalkDrop");
        return client;
    });

    public static HttpClient Shared => SharedLazy.Value;
}
