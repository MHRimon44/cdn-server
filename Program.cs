using System.Net;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;
using SaraCdn;
using Yarp.ReverseProxy.Forwarder;

// All settings come from ONE .env file next to the app (exactly one block uncommented, like the app's .env).
// It decides the environment too, so IIS's default "Production" can't override it.
var envFileValues = EnvFileReader.Read();

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    EnvironmentName = envFileValues["ENVIRONMENT"],
});

builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
{
    ["Cdn:OriginBaseUrl"] = envFileValues["ORIGIN_BASE_URL"],
    ["Cdn:ImageToken:AppKeys:0"] = envFileValues["APP_KEY"],
    ["Cdn:ImageToken:SigningKeys:0"] = envFileValues["SIGNING_KEY"],
    ["Swagger:Enabled"] = envFileValues.GetValueOrDefault("SWAGGER_ENABLED", "false"),
});

builder.Services.AddOptions<CdnOptions>()
    .Bind(builder.Configuration.GetSection("Cdn"))
    .Validate(cdnOptions => Uri.IsWellFormedUriString(cdnOptions.OriginBaseUrl, UriKind.Absolute), "ORIGIN_BASE_URL in .env is not a valid URL")
    .Validate(cdnOptions => cdnOptions.ImageToken.SigningKeys.All(signingKey => signingKey.Length >= 32), "SIGNING_KEY in .env must be 32+ characters")
    .Validate(cdnOptions => cdnOptions.ImageToken.AppKeys.All(appKey => appKey.Length >= 16), "APP_KEY in .env must be 16+ characters")
    .Validate(cdnOptions => cdnOptions.WebpConversion.Quality is >= 1 and <= 100, "Cdn:WebpConversion:Quality must be 1-100")
    .ValidateOnStart();

builder.Services.AddSingleton<ImageTokenService>();
builder.Services.AddHttpForwarder();

// Swagger: a test page at /swagger. On only when SWAGGER_ENABLED=true in .env.
var swaggerEnabled = builder.Configuration.GetValue<bool>("Swagger:Enabled");
if (swaggerEnabled)
{
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(swaggerOptions =>
    {
        swaggerOptions.SwaggerDoc("v1", new OpenApiInfo { Title = "Sara CDN", Version = "v1" });

        // "Authorize" button: paste the image token once, every image test sends it in X-Image-Token.
        swaggerOptions.AddSecurityDefinition(ImageTokenService.ImageTokenHeaderName, new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Header,
            Name = ImageTokenService.ImageTokenHeaderName,
            Description = "Token from POST /__proxy/token",
        });
        swaggerOptions.OperationFilter<SwaggerTestFieldsFilter>();
    });
}

var app = builder.Build();

var cdnOptions = app.Services.GetRequiredService<IOptions<CdnOptions>>().Value;
var originBaseUrl = cdnOptions.OriginBaseUrl;
var environmentName = app.Environment.EnvironmentName;

// One line at startup, so after deploying you can see which .env block is active (only the start of the key is shown).
app.Logger.LogInformation("Using .env -> {EnvironmentName} | {OriginBaseUrl} | app key {AppKeyStart}... | swagger {SwaggerState}",
    environmentName, originBaseUrl, envFileValues["APP_KEY"][..6], swaggerEnabled ? "on" : "off");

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

if (swaggerEnabled)
{
    app.UseSwagger();
    app.UseSwaggerUI(swaggerUiOptions =>
    {
        swaggerUiOptions.DocumentTitle = $"Sara CDN ({environmentName})";
        // Swagger writes "/" inside imagePath as %2F; turn it back into "/" so the real image path is requested.
        swaggerUiOptions.UseRequestInterceptor("(request) => { request.url = request.url.replace(/%2F/gi, '/'); return request; }");
    });
}

app.MapGet("/__proxy/health", () => Results.Ok(new { status = "ok" }))
    .WithTags("Test")
    .WithSummary("Is the server running? Returns {\"status\":\"ok\"}");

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
})
    .WithTags("Test")
    .WithSummary("Get an image token. Needs the app key in X-App-Key.")
    .Produces<ImageTokenResponse>()
    .Produces(StatusCodes.Status401Unauthorized);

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
})
    .WithTags("Test")
    .WithSummary("Load an image through the CDN. jpg/jpeg/png/tiff/avif come back as WebP.")
    .Produces(StatusCodes.Status200OK, contentType: "image/webp")
    .Produces(StatusCodes.Status401Unauthorized)
    .Produces(StatusCodes.Status404NotFound);

app.Run();
