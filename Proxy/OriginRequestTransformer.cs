using System.Net;
using SaraCdn.ImageTokens;
using SaraCdn.WebpConversion;
using Yarp.ReverseProxy.Forwarder;

namespace SaraCdn.Proxy;

public class OriginRequestTransformer : HttpTransformer
{
    public const string WebpOutcomeItemKey = "WebpOutcome";

    private const string WebpEtagMarker = "-webp";
    private const string RequestedWebpVersionItemKey = "RequestedWebpVersion";
    private const string HeadSentAsGetItemKey = "HeadSentAsGet";

    private readonly WebpImageConverter webpImageConverter;

    public OriginRequestTransformer(WebpImageConverter webpImageConverter)
    {
        this.webpImageConverter = webpImageConverter;
    }

    public override async ValueTask TransformRequestAsync(
        HttpContext httpContext,
        HttpRequestMessage originRequest,
        string originBaseUrl,
        CancellationToken cancellationToken)
    {
        await base.TransformRequestAsync(httpContext, originRequest, originBaseUrl, cancellationToken);
        originRequest.Headers.Host = null;
        originRequest.Headers.Remove(CdnHeaderNames.ImageToken);

        if (webpImageConverter.Enabled && HttpMethods.IsHead(httpContext.Request.Method))
        {
            httpContext.Items[HeadSentAsGetItemKey] = true;
            originRequest.Method = HttpMethod.Get;
        }

        var ifNoneMatchFromApp = httpContext.Request.Headers.IfNoneMatch.ToString();
        if (ifNoneMatchFromApp.Contains(WebpEtagMarker + "\""))
        {
            httpContext.Items[RequestedWebpVersionItemKey] = true;
            originRequest.Headers.Remove("If-None-Match");
            originRequest.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatchFromApp.Replace(WebpEtagMarker + "\"", "\""));
        }
    }

    public override async ValueTask<bool> TransformResponseAsync(
        HttpContext httpContext,
        HttpResponseMessage? originResponse,
        CancellationToken cancellationToken)
    {
        var copyBodyUnchanged = await base.TransformResponseAsync(httpContext, originResponse, cancellationToken);
        if (originResponse is null || !copyBodyUnchanged) return copyBodyUnchanged;

        if (originResponse.StatusCode == HttpStatusCode.NotModified && httpContext.Items.ContainsKey(RequestedWebpVersionItemKey))
        {
            AddWebpMarkerToEtag(httpContext.Response);
            return true;
        }

        var isHeadRequest = httpContext.Items.ContainsKey(HeadSentAsGetItemKey);

        var originContentType = originResponse.Content.Headers.ContentType?.ToString();
        var shouldConvert = webpImageConverter.Enabled
            && originResponse.StatusCode == HttpStatusCode.OK
            && originResponse.Content.Headers.ContentEncoding.Count == 0
            && WebpImageConverter.IsConvertible(originContentType);
        if (!shouldConvert) return !isHeadRequest;

        var originContentLength = originResponse.Content.Headers.ContentLength;
        if (originContentLength > webpImageConverter.MaxSourceBytes)
        {
            httpContext.Items[WebpOutcomeItemKey] = $"{originContentLength} B is over the size limit, sent original";
            return !isHeadRequest;
        }

        var originBodyStream = await originResponse.Content.ReadAsStreamAsync(cancellationToken);
        var sourceBuffer = new MemoryStream();
        var readBuffer = new byte[81920];
        int bytesRead;
        while ((bytesRead = await originBodyStream.ReadAsync(readBuffer, cancellationToken)) > 0)
        {
            sourceBuffer.Write(readBuffer, 0, bytesRead);
            if (sourceBuffer.Length > webpImageConverter.MaxSourceBytes)
            {
                httpContext.Items[WebpOutcomeItemKey] = "over the size limit, sent original";
                if (isHeadRequest) return false;
                await httpContext.Response.Body.WriteAsync(sourceBuffer.ToArray(), cancellationToken);
                await originBodyStream.CopyToAsync(httpContext.Response.Body, cancellationToken);
                return false;
            }
        }

        var sourceBytes = sourceBuffer.ToArray();
        var sourceFormatName = WebpImageConverter.GetMediaType(originContentType)!.Replace("image/", "");

        WebpConversionResult conversionResult;
        try
        {
            conversionResult = await webpImageConverter.ConvertAsync(sourceBytes, cancellationToken);
        }
        catch (Exception conversionException) when (conversionException is not OperationCanceledException)
        {
            conversionResult = new WebpConversionResult(null, $"cannot read ({conversionException.Message.Split('\n')[0]}), sent original");
        }

        if (conversionResult.WebpBytes is null)
        {
            httpContext.Items[WebpOutcomeItemKey] = $"{sourceFormatName} {sourceBytes.Length} B | {conversionResult.Outcome}";
            if (!isHeadRequest) await httpContext.Response.Body.WriteAsync(sourceBytes, cancellationToken);
            return false;
        }

        var webpBytes = conversionResult.WebpBytes;
        var sizeChangePercent = (long)webpBytes.Length * 100 / Math.Max(sourceBytes.Length, 1) - 100;
        httpContext.Items[WebpOutcomeItemKey] =
            $"{sourceFormatName} {sourceBytes.Length} B → webp {webpBytes.Length} B ({sizeChangePercent:+0;-0}%) | {conversionResult.Outcome}";

        var appResponse = httpContext.Response;
        appResponse.ContentType = WebpImageConverter.WebpContentType;
        appResponse.ContentLength = webpBytes.Length;
        appResponse.Headers.Remove("Accept-Ranges"); // ranges would point into the original file, not the WebP
        appResponse.Headers.Remove("Content-MD5");
        AddWebpMarkerToEtag(appResponse);

        if (!isHeadRequest) await appResponse.Body.WriteAsync(webpBytes, cancellationToken);
        return false;
    }
    private static void AddWebpMarkerToEtag(HttpResponse appResponse)
    {
        var originEtag = appResponse.Headers.ETag.ToString();
        if (originEtag.EndsWith('"') && !originEtag.EndsWith(WebpEtagMarker + "\""))
            appResponse.Headers.ETag = originEtag[..^1] + WebpEtagMarker + "\"";
    }
}
