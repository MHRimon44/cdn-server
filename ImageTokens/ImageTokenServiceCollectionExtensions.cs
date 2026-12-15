namespace SaraCdn.ImageTokens;

public static class ImageTokenServiceCollectionExtensions
{
    public static IServiceCollection AddImageTokens(this IServiceCollection services)
    {
        services.AddSingleton<ImageTokenService>();
        return services;
    }
}
