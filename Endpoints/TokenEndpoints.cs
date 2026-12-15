using SaraCdn.ImageTokens;

namespace SaraCdn.Endpoints;

public static class TokenEndpoints
{
    public const string TokenPath = "/__proxy/token";

    public static IEndpointRouteBuilder MapTokenEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(TokenPath, CreateImageToken)
            .WithTags("Test")
            .WithSummary("Get an image token. Needs the app key in X-App-Key.")
            .Produces<ImageTokenResponse>()
            .Produces(StatusCodes.Status401Unauthorized);

        return endpoints;
    }

    private static IResult CreateImageToken(HttpContext httpContext, ImageTokenService imageTokenService, ILogger<Program> logger)
    {
        httpContext.Response.Headers.CacheControl = "no-store";

        var givenAppKey = httpContext.Request.Headers[CdnHeaderNames.AppKey].ToString();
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
    }
}
