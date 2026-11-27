using ClaimsPlatform.Modules.Claims.Domain;
using ClaimsPlatform.SharedKernel.Security;

namespace ClaimsPlatform.Modules.Claims.Persistence;

/// <summary>Every claim query starts from <c>ApplyScope</c> (ARCHITECTURE.md §4.3). Out-of-scope claims are simply absent from results.</summary>
public static class ClaimScopeExtensions
{
    public static IQueryable<Claim> ApplyScope(this IQueryable<Claim> claims, MarketAccessScope scope)
    {
        if (scope.IsClaimant) return claims.Where(c => c.ClaimantId == scope.UserId);
        var markets = scope.AuthorisedMarkets.ToList();
        return claims.Where(c => markets.Contains(c.MarketCode));
    }

    /// <summary>Claimants never receive Internal activities (D21); applied in the query, not in the UI.</summary>
    public static IEnumerable<ClaimActivity> VisibleTo(this IEnumerable<ClaimActivity> activities, MarketAccessScope scope) =>
        scope.IsClaimant ? activities.Where(a => a.Visibility == ActivityVisibility.Public) : activities;
}
