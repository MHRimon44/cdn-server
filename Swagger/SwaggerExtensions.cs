using Microsoft.OpenApi.Models;
using SaraCdn.ImageTokens;

namespace SaraCdn.Swagger;

/// Swagger: a test page at /swagger. On only when SWAGGER_ENABLED=true in .env.
public static class SwaggerExtensions
{
    public const string SwaggerEnabledSettingName = "Swagger:Enabled";

    public static bool IsSwaggerEnabled(IConfiguration configuration) => configuration.GetValue<bool>(SwaggerEnabledSettingName);

    public static IServiceCollection AddCdnSwagger(this IServiceCollection services, IConfiguration configuration)
    {
        if (!IsSwaggerEnabled(configuration)) return services;

        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(swaggerOptions =>
        {
            swaggerOptions.SwaggerDoc("v1", new OpenApiInfo { Title = "Sara CDN", Version = "v1" });

            // "Authorize" button: paste the image token once, every image test sends it in X-Image-Token.
            swaggerOptions.AddSecurityDefinition(CdnHeaderNames.ImageToken, new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Header,
                Name = CdnHeaderNames.ImageToken,
                Description = "Token from POST /__proxy/token",
            });
            swaggerOptions.OperationFilter<SwaggerTestFieldsFilter>();
        });
        return services;
    }

    public static WebApplication UseCdnSwagger(this WebApplication app)
    {
        if (!IsSwaggerEnabled(app.Configuration)) return app;

        app.UseSwagger();
        app.UseSwaggerUI(swaggerUiOptions =>
        {
            swaggerUiOptions.DocumentTitle = $"Sara CDN ({app.Environment.EnvironmentName})";
            // Swagger writes "/" inside imagePath as %2F; turn it back into "/" so the real image path is requested.
            swaggerUiOptions.UseRequestInterceptor("(request) => { request.url = request.url.replace(/%2F/gi, '/'); return request; }");
        });
        return app;
    }
}
