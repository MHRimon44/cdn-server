using SaraCdn.ImageTokens;
using SaraCdn.Proxy;
using Yarp.ReverseProxy.Forwarder;

namespace SaraCdn.Endpoints;

public static class ImageEndpoints
{
    public const string ImagesRoutePattern = "/Images/{**imagePath}";

    public static IEndpointRouteBuilder MapImageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapMethods(ImagesRoutePattern, [HttpMethods.Get, HttpMethods.Head], ForwardImageAsync)
            .WithTags("Test")
            .WithSummary("Load an image through the CDN. jpg/jpeg/png/tiff/avif come back as WebP.")
            .Produces(StatusCodes.Status200OK, contentType: "image/webp")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return endpoints;
    }

    private static async Task ForwardImageAsync(
        HttpContext httpContext, OriginForwarder originForwarder, ImageTokenService imageTokenService, ILogger<Program> logger)
    {
        //commmentout
        // var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        // var requestPath = httpContext.Request.Path + httpContext.Request.QueryString;

        var imageToken = httpContext.Request.Headers[CdnHeaderNames.ImageToken].ToString();
        var tokenCheckResult = await imageTokenService.CheckTokenAsync(imageToken);

        if (tokenCheckResult != ImageTokenCheckResult.Valid && imageTokenService.EnforceToken)
        {
            //logger
            // logger.LogWarning("401 {Path} | token {TokenCheckResult}", requestPath, tokenCheckResult);
            httpContext.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var forwarderError = await originForwarder.ForwardAsync(httpContext);

        if (forwarderError != ForwarderError.None)
        {
            //logger
            // var errorDetails = httpContext.GetForwarderErrorFeature()?.Exception;
            // logger.LogWarning(errorDetails, "FAILED ({ForwarderError}) {Path} in {ElapsedMs} ms",
            // forwarderError, requestPath, stopwatch.ElapsedMilliseconds);
            return;
        }
        //logger
        // var imageResult = httpContext.Items[OriginRequestTransformer.WebpOutcomeItemKey] as string ?? httpContext.Response.ContentType ?? "no body";

        // var imageLogLevel = imageResult.Contains("sent original") ? LogLevel.Warning : LogLevel.Information;
        // logger.Log(imageLogLevel, "{StatusCode} {Path} | {ImageResult} | {ElapsedMs} ms | token {TokenCheckResult}",
        // httpContext.Response.StatusCode, requestPath, imageResult, stopwatch.ElapsedMilliseconds, tokenCheckResult);
    }
}
