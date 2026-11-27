using System.Security.Claims;
using ClaimsPlatform.Modules.Identity.Domain;
using ClaimsPlatform.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Modules.Identity.Application;

/// <summary>
/// Resolves the caller's <see cref="MarketAccessScope"/> from the database on every request (§8.1): a deactivated user
/// or revoked market grant takes effect immediately, even while an older token is still valid.
/// Business endpoints in later milestones depend on this for market and ownership checks.
/// </summary>
public sealed class CurrentUserScope(DbContext db)
{
    public async Task<(User User, MarketAccessScope Scope)?> ResolveAsync(ClaimsPrincipal principal, CancellationToken ct = default)
    {
        if (!Guid.TryParse(principal.FindFirstValue(AppClaimTypes.Subject), out var userId)) return null;

        var user = await db.Set<User>().Include(u => u.MarketAccess).AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == userId && u.IsActive, ct);
        if (user is null) return null;

        var markets = user.Role == UserRole.Manager ? user.AuthorisedMarkets() : [user.MarketCode];
        return (user, new MarketAccessScope(user.Id, user.Role, markets));
    }
}
