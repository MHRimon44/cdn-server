namespace SaraCdn.WebpConversion;

public static class WebpConversionServiceCollectionExtensions
{
    public static IServiceCollection AddWebpConversion(this IServiceCollection services)
    {
        services.AddSingleton<WebpImageConverter>();
        return services;
    }
}
