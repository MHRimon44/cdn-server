using Microsoft.Extensions.Options;
using SaraCdn.Swagger;

namespace SaraCdn.Configuration;

public static class ConfigurationExtensions
{
    /// Puts the .env values into the app settings and checks them when the server starts.
    public static WebApplicationBuilder AddCdnConfiguration(this WebApplicationBuilder builder, IReadOnlyDictionary<string, string> envFileValues)
    {
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"{CdnOptions.SectionName}:OriginBaseUrl"] = envFileValues["ORIGIN_BASE_URL"],
            [$"{CdnOptions.SectionName}:ImageToken:AppKeys:0"] = envFileValues["APP_KEY"],
            [$"{CdnOptions.SectionName}:ImageToken:SigningKeys:0"] = envFileValues["SIGNING_KEY"],
            [SwaggerExtensions.SwaggerEnabledSettingName] = envFileValues.GetValueOrDefault("SWAGGER_ENABLED", "false"),
        });

        builder.Services.AddOptions<CdnOptions>()
            .Bind(builder.Configuration.GetSection(CdnOptions.SectionName))
            .Validate(cdnOptions => Uri.IsWellFormedUriString(cdnOptions.OriginBaseUrl, UriKind.Absolute), "ORIGIN_BASE_URL in .env is not a valid URL")
            .Validate(cdnOptions => cdnOptions.ImageToken.SigningKeys.All(signingKey => signingKey.Length >= 32), "SIGNING_KEY in .env must be 32+ characters")
            .Validate(cdnOptions => cdnOptions.ImageToken.AppKeys.All(appKey => appKey.Length >= 16), "APP_KEY in .env must be 16+ characters")
            .Validate(cdnOptions => cdnOptions.WebpConversion.Quality is >= 1 and <= 100, "Cdn:WebpConversion:Quality must be 1-100")
            .ValidateOnStart();

        return builder;
    }

    /// One line at startup, so after deploying you can see which .env block is active (only the start of the key is shown).
    public static void LogActiveEnvBlock(this WebApplication app, IReadOnlyDictionary<string, string> envFileValues)
    {
        var cdnOptions = app.Services.GetRequiredService<IOptions<CdnOptions>>().Value;
        var environmentName = app.Environment.EnvironmentName;
        var originBaseUrl = cdnOptions.OriginBaseUrl;

        app.Logger.LogInformation("Using .env -> {EnvironmentName} | {OriginBaseUrl} | app key {AppKeyStart}... | swagger {SwaggerState}",
            environmentName, originBaseUrl, envFileValues["APP_KEY"][..6], SwaggerExtensions.IsSwaggerEnabled(app.Configuration) ? "on" : "off");

        //logger
        // app.Logger.LogInformation("Environment: {EnvironmentName} | Forwarding to: {OriginBaseUrl} | Enforce image token: {EnforceToken} | Token lifetime: {LifetimeMinutes} min",
        //     environmentName, originBaseUrl, cdnOptions.ImageToken.EnforceToken, cdnOptions.ImageToken.LifetimeMinutes);
        // app.Logger.LogInformation("WebP conversion (jpg/jpeg/png/tiff/avif): {WebpEnabled} | Quality: {WebpQuality} | Max source: {MaxSourceMegabytes} MB, {MaxMegapixels} megapixels",
        //     cdnOptions.WebpConversion.Enabled, cdnOptions.WebpConversion.Quality, cdnOptions.WebpConversion.MaxSourceMegabytes, cdnOptions.WebpConversion.MaxMegapixels);
    }
}
