using System.Net;
using Microsoft.Extensions.Options;
using SaraCdn;
using Yarp.ReverseProxy.Forwarder;

var builder = WebApplication.CreateBuilder(args);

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
    .Validate(cdnOptions => cdnOptions.WebpConversion.Quality is >= 1 and <= 100, "Cdn:WebpConversion:Quality must be 1-100")
    .Validate(cdnOptions => cdnOptions.ImageToken.AppKeys.Count > 0 && cdnOptions.ImageToken.AppKeys.All(appKey => appKey.Length >= 16),
        $"APP_KEY (16+ characters) is missing in {Path.GetFileName(envFilePath)}")
    .ValidateOnStart();

builder.Services.AddSingleton<ImageTokenService>();
builder.Services.AddHttpForwarder();

var app = builder.Build();

var cdnOptions = app.Services.GetRequiredService<IOptions<CdnOptions>>().Value;
var originBaseUrl = cdnOptions.OriginBaseUrl;
var environmentName = app.Environment.EnvironmentName;

//logger
// app.Logger.LogInformation("Environment: {EnvironmentName} | Forwarding to: {OriginBaseUrl} | Enforce image token: {EnforceToken} | Token lifetime: {LifetimeMinutes} min",
//     environmentName, originBaseUrl, cdnOptions.ImageToken.EnforceToken, cdnOptions.ImageToken.LifetimeMinutes);
// app.Logger.LogInformation("WebP conversion (jpg/jpeg/png/tiff/avif): {WebpEnabled} | Quality: {WebpQuality} | Max source: {MaxSourceMegabytes} MB, {MaxMegapixels} megapixels",
//     cdnOptions.WebpConversion.Enabled, cdnOptions.WebpConversion.Quality, cdnOptions.WebpConversion.MaxSourceMegabytes, cdnOptions.WebpConversion.MaxMegapixels);

var originHttpClient = new HttpMessageInvoker(new SocketsHttpHandler
{
    UseProxy = false,
    AllowAutoRedirect = false,
    AutomaticDecompression = DecompressionMethods.None,
    UseCookies = false,
    ActivityHeadersPropagator = null,
    EnableMultipleHttp2Connections = true,
    ConnectTimeout = TimeSpan.FromSeconds(15),
});
var forwarderRequestConfig = new ForwarderRequestConfig { ActivityTimeout = TimeSpan.FromSeconds(100) };
var originRequestTransformer = new OriginRequestTransformer(new WebpImageConverter(cdnOptions.WebpConversion));

app.MapGet("/__proxy/health", () => Results.Ok(new { status = "ok" }));

app.MapPost("/__proxy/token", (HttpContext httpContext, ImageTokenService imageTokenService, ILogger<Program> logger) =>
{
    httpContext.Response.Headers.CacheControl = "no-store";

    var givenAppKey = httpContext.Request.Headers[ImageTokenService.AppKeyHeaderName].ToString();
    if (!imageTokenService.IsValidAppKey(givenAppKey))
    {
        //logger
        // logger.LogWarning("TOKEN REJECTED (wrong app key) from {RemoteIp}", httpContext.Connection.RemoteIpAddress);
        return Results.Unauthorized();
    }

    var imageTokenResponse = imageTokenService.CreateToken();
    //logger
    // logger.LogInformation("TOKEN ISSUED, expires {ExpiresAt}", imageTokenResponse.ExpiresAt);
    return Results.Ok(imageTokenResponse);
});

app.MapMethods("/Images/{**imagePath}", ["GET", "HEAD"], async (
    HttpContext httpContext, IHttpForwarder httpForwarder, ImageTokenService imageTokenService, ILogger<Program> logger) =>
{
    //commmentout
    // var stopwatch = System.Diagnostics.Stopwatch.StartNew();
    // var requestPath = httpContext.Request.Path + httpContext.Request.QueryString;

    var imageToken = httpContext.Request.Headers[ImageTokenService.ImageTokenHeaderName].ToString();
    var tokenCheckResult = await imageTokenService.CheckTokenAsync(imageToken);

    if (tokenCheckResult != ImageTokenCheckResult.Valid && imageTokenService.EnforceToken)
    {
        //logger
        // logger.LogWarning("401 {Path} | token {TokenCheckResult}", requestPath, tokenCheckResult);
        httpContext.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }

    var forwarderError = await httpForwarder.SendAsync(
        httpContext, originBaseUrl, originHttpClient, forwarderRequestConfig, originRequestTransformer);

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
});

app.Run();
