using System.Net;
using Microsoft.Extensions.Options;
using SaraCdn;
using Yarp.ReverseProxy.Forwarder;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptions<CdnOptions>()
    .Bind(builder.Configuration.GetSection("Cdn"))
    .Validate(cdnOptions => Uri.IsWellFormedUriString(cdnOptions.OriginBaseUrl, UriKind.Absolute), "Cdn:OriginBaseUrl is missing")
    .ValidateOnStart();

builder.Services.AddHttpForwarder();

var app = builder.Build();

var originBaseUrl = app.Services.GetRequiredService<IOptions<CdnOptions>>().Value.OriginBaseUrl;
var environmentName = app.Environment.EnvironmentName;
app.Logger.LogInformation("Environment: {EnvironmentName} | Forwarding to: {OriginBaseUrl}", environmentName, originBaseUrl);

// One shared connection pool to the backend. No redirects, cookies or decompression:
// the app receives exactly what the backend sends.
var originHttpClient = new HttpMessageInvoker(new SocketsHttpHandler
{
    UseProxy = false,
    AllowAutoRedirect = false,
    AutomaticDecompression = DecompressionMethods.None,
    UseCookies = false,
    ActivityHeadersPropagator = null, // don't add a traceparent header the app didn't send
    EnableMultipleHttp2Connections = true,
    ConnectTimeout = TimeSpan.FromSeconds(15),
});
var forwarderRequestConfig = new ForwarderRequestConfig { ActivityTimeout = TimeSpan.FromSeconds(100) };
var originRequestTransformer = new OriginRequestTransformer();

// Proxy's own health check. Unusual path so it never hides a backend route.
app.MapGet("/__proxy/health", () => Results.Ok(new { environment = environmentName, origin = originBaseUrl }));

// Only image paths are forwarded to the backend, unchanged. Any other path gets 404 from this server.
app.MapMethods("/Images/{**imagePath}", ["GET", "HEAD"], async (HttpContext httpContext, IHttpForwarder httpForwarder, ILogger<Program> logger) =>
{
    var stopwatch = System.Diagnostics.Stopwatch.StartNew();

    var forwarderError = await httpForwarder.SendAsync(
        httpContext, originBaseUrl, originHttpClient, forwarderRequestConfig, originRequestTransformer);

    var requestPath = httpContext.Request.Path + httpContext.Request.QueryString;

    if (forwarderError != ForwarderError.None)
    {
        var errorDetails = httpContext.GetForwarderErrorFeature()?.Exception;
        logger.LogWarning(errorDetails, "FAILED ({ForwarderError}) {Path} in {ElapsedMs} ms",
            forwarderError, requestPath, stopwatch.ElapsedMilliseconds);
        return;
    }

    // Like console.log in RN: one line per image request.
    logger.LogInformation("{StatusCode} {Path} | {ContentType} | {ElapsedMs} ms",
        httpContext.Response.StatusCode, requestPath, httpContext.Response.ContentType, stopwatch.ElapsedMilliseconds);
});

app.Run();
