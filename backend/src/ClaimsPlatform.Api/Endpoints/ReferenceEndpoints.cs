using ClaimsPlatform.SharedKernel.Markets;

namespace ClaimsPlatform.Api.Endpoints;

public sealed record MarketResponse(string Code, string Name, string CurrencyCode, int CurrencyDecimals);

public static class ReferenceEndpoints
{
    public static IEndpointRouteBuilder MapReferenceEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/markets", (IMarketCatalog catalog) =>
                TypedResults.Ok(catalog.Active.Select(m => new MarketResponse(m.Code, m.Name, m.CurrencyCode, m.CurrencyDecimals)).ToList()))
            .RequireAuthorization()
            .WithTags("Reference data")
            .WithSummary("Active markets from configuration (ARCHITECTURE.md §8.1).");
        return api;
    }
}
