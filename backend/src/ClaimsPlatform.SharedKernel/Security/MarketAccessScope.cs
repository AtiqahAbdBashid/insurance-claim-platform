using ClaimsPlatform.SharedKernel.Markets;

namespace ClaimsPlatform.SharedKernel.Security;

public enum UserRole
{
    Claimant,
    ClaimsOfficer,
    Manager,
}

public static class AppRoles
{
    public const string Claimant = nameof(UserRole.Claimant);
    public const string ClaimsOfficer = nameof(UserRole.ClaimsOfficer);
    public const string Manager = nameof(UserRole.Manager);
}

public static class AuthPolicies
{
    public const string Claimant = "Claimant";
    public const string ClaimsOfficer = "ClaimsOfficer";
    public const string Manager = "Manager";
    public const string Staff = "Staff";
}

public static class AppClaimTypes
{
    public const string Subject = "sub";
    public const string Role = "role";
    public const string HomeMarket = "market";
    public const string Markets = "markets";
}

public enum MarketFilterOutcome { Ok, Unsupported, Forbidden }

public sealed record MarketFilterResult(MarketFilterOutcome Outcome, IReadOnlyList<string> Markets);

/// <summary>
/// Server-side access scope for the current request (ARCHITECTURE.md §4.3). Built from the database on each request,
/// not from token claims alone, so revoked users or market grants take effect immediately (§8.1).
/// </summary>
public sealed record MarketAccessScope(Guid UserId, UserRole Role, IReadOnlyList<string> AuthorisedMarkets)
{
    public bool IsClaimant => Role == UserRole.Claimant;
    public bool IsStaff => Role is UserRole.ClaimsOfficer or UserRole.Manager;

    public bool CanAccessMarket(string marketCode) => AuthorisedMarkets.Contains(marketCode, StringComparer.Ordinal);

    /// <summary>§4.5: omitted → all authorised markets; unknown code → Unsupported; known but not authorised → Forbidden.</summary>
    public MarketFilterResult ResolveMarketFilter(string? requested, IMarketCatalog catalog)
    {
        if (string.IsNullOrWhiteSpace(requested)) return new(MarketFilterOutcome.Ok, AuthorisedMarkets);
        if (!catalog.IsSupported(requested)) return new(MarketFilterOutcome.Unsupported, []);
        return CanAccessMarket(requested)
            ? new(MarketFilterOutcome.Ok, [requested])
            : new(MarketFilterOutcome.Forbidden, []);
    }
}
