using System.Net;
using Microsoft.Extensions.Options;
using SaraCdn.Configuration;
using Yarp.ReverseProxy.Forwarder;

namespace SaraCdn.Proxy;

/// Sends the app's request to the backend (ORIGIN_BASE_URL) and writes the backend's answer back to the app.
public sealed class OriginForwarder : IDisposable
{
    private readonly IHttpForwarder httpForwarder;
    private readonly OriginRequestTransformer originRequestTransformer;
    private readonly string originBaseUrl;
    private readonly ForwarderRequestConfig forwarderRequestConfig = new() { ActivityTimeout = TimeSpan.FromSeconds(100) };

    // One shared connection pool to the backend. No redirects, cookies or decompression.
    private readonly HttpMessageInvoker originHttpClient = new(new SocketsHttpHandler
    {
        UseProxy = false,
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.None,
        UseCookies = false,
        ActivityHeadersPropagator = null,
        EnableMultipleHttp2Connections = true,
        ConnectTimeout = TimeSpan.FromSeconds(15),
    });

    public OriginForwarder(IHttpForwarder httpForwarder, OriginRequestTransformer originRequestTransformer, IOptions<CdnOptions> cdnOptions)
    {
        this.httpForwarder = httpForwarder;
        this.originRequestTransformer = originRequestTransformer;
        originBaseUrl = cdnOptions.Value.OriginBaseUrl;
    }

    public async Task<ForwarderError> ForwardAsync(HttpContext httpContext) =>
        await httpForwarder.SendAsync(httpContext, originBaseUrl, originHttpClient, forwarderRequestConfig, originRequestTransformer);

    public void Dispose() => originHttpClient.Dispose();
}
