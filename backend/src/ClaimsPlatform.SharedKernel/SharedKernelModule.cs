using ClaimsPlatform.SharedKernel.Markets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClaimsPlatform.SharedKernel;

public static class SharedKernelModule
{
    public static IServiceCollection AddSharedKernel(this IServiceCollection services, IConfiguration configuration)
    {
        var markets = configuration.GetSection("Markets").Get<List<MarketDefinition>>() ?? [];
        services.AddSingleton<IMarketCatalog>(new MarketCatalog(markets)); // validated eagerly: fail fast on bad config
        services.AddSingleton(TimeProvider.System);
        return services;
    }
}
