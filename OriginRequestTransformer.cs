using Yarp.ReverseProxy.Forwarder;

namespace SaraCdn;

/// Forwards the app's image request to the backend exactly as it came
/// (path, query, headers) and returns the backend's response exactly as it came.
/// Only changes: the Host header becomes the backend's host (otherwise Cloudflare rejects the request),
/// and the X-Image-Token header is removed (it is only meant for this server, not the backend).
public class OriginRequestTransformer : HttpTransformer
{
    public override async ValueTask TransformRequestAsync(
        HttpContext httpContext,
        HttpRequestMessage originRequest,
        string originBaseUrl,
        CancellationToken cancellationToken)
    {
        await base.TransformRequestAsync(httpContext, originRequest, originBaseUrl, cancellationToken);
        originRequest.Headers.Host = null; // use the backend's host
        originRequest.Headers.Remove(ImageTokenService.ImageTokenHeaderName);
    }
}
