namespace SaraCdn.Endpoints;

public static class HealthEndpoints
{
    public const string HealthPath = "/__proxy/health";

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(HealthPath, () => Results.Ok(new { status = "ok" }))
            .WithTags("Test")
            .WithSummary("Is the server running? Returns {\"status\":\"ok\"}");

        return endpoints;
    }
}
