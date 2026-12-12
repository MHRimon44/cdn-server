using System.Net;
using Microsoft.Extensions.Options;
using SaraCdn;
using Yarp.ReverseProxy.Forwarder;

var builder = WebApplication.CreateBuilder(args);

// Keys come from .env.development / .env.staging / .env.production (like RN). These files are not in git.
var envFilePath = Path.Combine(builder.Environment.ContentRootPath, $".env.{builder.Environment.EnvironmentName.ToLowerInvariant()}");
if (File.Exists(envFilePath))
{
    var envValues = File.ReadAllLines(envFilePath)
        .Where(line => line.Contains('=') && !line.TrimStart().StartsWith('#'))
        .Select(line => line.Split('=', 2))
        .ToDictionary(parts => parts[0].Trim(), parts => parts[1].Trim());

    var keysFromEnvFile = new Dictionary<string, string?>();
    if (envValues.TryGetValue("SIGNING_KEY", out var signingKey)) keysFromEnvFile["Cdn:ImageToken:SigningKeys:0"] = signingKey;
    if (envValues.TryGetValue("APP_KEY", out var appKey)) keysFromEnvFile["Cdn:ImageToken:AppKeys:0"] = appKey;
    builder.Configuration.AddInMemoryCollection(keysFromEnvFile);
}

builder.Services.AddOptions<CdnOptions>()
    .Bind(builder.Configuration.GetSection("Cdn"))
    .Validate(cdnOptions => Uri.IsWellFormedUriString(cdnOptions.OriginBaseUrl, UriKind.Absolute), "Cdn:OriginBaseUrl is missing")
    .Validate(cdnOptions => cdnOptions.ImageToken.SigningKeys.Count > 0 && cdnOptions.ImageToken.SigningKeys.All(signingKey => signingKey.Length >= 32),
        $"SIGNING_KEY (32+ characters) is missing in {Path.GetFileName(envFilePath)}")
    .Validate(cdnOptions => cdnOptions.ImageToken.AppKeys.Count > 0 && cdnOptions.ImageToken.AppKeys.All(appKey => appKey.Length >= 16),
        $"APP_KEY (16+ characters) is missing in {Path.GetFileName(envFilePath)}")
    .ValidateOnStart();

builder.Services.AddSingleton<ImageTokenService>();
builder.Services.AddHttpForwarder();

var app = builder.Build();

var cdnOptions = app.Services.GetRequiredService<IOptions<CdnOptions>>().Value;
var originBaseUrl = cdnOptions.OriginBaseUrl;
var environmentName = app.Environment.EnvironmentName;
app.Logger.LogInformation("Environment: {EnvironmentName} | Forwarding to: {OriginBaseUrl} | Enforce image token: {EnforceToken} | Token lifetime: {LifetimeMinutes} min",
    environmentName, originBaseUrl, cdnOptions.ImageToken.EnforceToken, cdnOptions.ImageToken.LifetimeMinutes);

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
// Says only "ok": the environment and backend address are in the startup log, not public.
app.MapGet("/__proxy/health", () => Results.Ok(new { status = "ok" }));

// App asks for an image token. Needs the app key in X-App-Key.
app.MapPost("/__proxy/token", (HttpContext httpContext, ImageTokenService imageTokenService, ILogger<Program> logger) =>
{
    httpContext.Response.Headers.CacheControl = "no-store";

    var givenAppKey = httpContext.Request.Headers[ImageTokenService.AppKeyHeaderName].ToString();
    if (!imageTokenService.IsValidAppKey(givenAppKey))
    {
        logger.LogWarning("TOKEN REJECTED (wrong app key) from {RemoteIp}", httpContext.Connection.RemoteIpAddress);
        return Results.Unauthorized();
    }

    var imageTokenResponse = imageTokenService.CreateToken();

    logger.LogInformation("TOKEN ISSUED, expires {ExpiresAt}", imageTokenResponse.ExpiresAt);
    return Results.Ok(imageTokenResponse);
});

// Only image paths are forwarded to the backend, unchanged. Any other path gets 404 from this server.
app.MapMethods("/Images/{**imagePath}", ["GET", "HEAD"], async (
    HttpContext httpContext, IHttpForwarder httpForwarder, ImageTokenService imageTokenService, ILogger<Program> logger) =>
{
    var stopwatch = System.Diagnostics.Stopwatch.StartNew();
    var requestPath = httpContext.Request.Path + httpContext.Request.QueryString;

    var imageToken = httpContext.Request.Headers[ImageTokenService.ImageTokenHeaderName].ToString();
    var tokenCheckResult = await imageTokenService.CheckTokenAsync(imageToken);

    if (tokenCheckResult != ImageTokenCheckResult.Valid && imageTokenService.EnforceToken)
    {
        logger.LogWarning("401 {Path} | token {TokenCheckResult}", requestPath, tokenCheckResult);
        httpContext.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }

    var forwarderError = await httpForwarder.SendAsync(
        httpContext, originBaseUrl, originHttpClient, forwarderRequestConfig, originRequestTransformer);

    if (forwarderError != ForwarderError.None)
    {
        var errorDetails = httpContext.GetForwarderErrorFeature()?.Exception;
        logger.LogWarning(errorDetails, "FAILED ({ForwarderError}) {Path} in {ElapsedMs} ms",
            forwarderError, requestPath, stopwatch.ElapsedMilliseconds);
        return;
    }

    // Like console.log in RN: one line per image request.
    logger.LogInformation("{StatusCode} {Path} | {ContentType} | {ElapsedMs} ms | token {TokenCheckResult}",
        httpContext.Response.StatusCode, requestPath, httpContext.Response.ContentType, stopwatch.ElapsedMilliseconds, tokenCheckResult);
});

app.Run();
