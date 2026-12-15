namespace SaraCdn.Proxy;

public static class ProxyServiceCollectionExtensions
{
    public static IServiceCollection AddOriginForwarder(this IServiceCollection services)
    {
        services.AddHttpForwarder();
        services.AddSingleton<OriginRequestTransformer>();
        services.AddSingleton<OriginForwarder>();
        return services;
    }
}
