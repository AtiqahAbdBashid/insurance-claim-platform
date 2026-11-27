using ClaimsPlatform.Modules.Claims.Domain;
using ClaimsPlatform.SharedKernel.Markets;
using ClaimsPlatform.SharedKernel.Security;

namespace ClaimsPlatform.Claims.Tests;

internal static class TestData
{
    public static readonly MarketDefinition Sg = new() { Code = "SG", Name = "Singapore", CurrencyCode = "SGD", CurrencyDecimals = 2, TimeZone = "Asia/Singapore" };
    // Test-only markets (D25): exercise other currency precisions without a seventh production market.
    public static readonly MarketDefinition ZeroDecimals = new() { Code = "ZZ", Name = "Test zero", CurrencyCode = "ZZZ", CurrencyDecimals = 0, TimeZone = "UTC" };
    public static readonly MarketDefinition ThreeDecimals = new() { Code = "QQ", Name = "Test three", CurrencyCode = "QQQ", CurrencyDecimals = 3, TimeZone = "UTC" };

    public static readonly Guid Claimant = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    public static readonly Guid OtherClaimant = Guid.Parse("00000000-0000-0000-0000-0000000000c2");
    public static readonly Guid OfficerA = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    public static readonly Guid OfficerB = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    public static readonly Guid Manager = Guid.Parse("00000000-0000-0000-0000-0000000000f1");
    public static readonly DateTime Now = new(2026, 11, 20, 2, 0, 0, DateTimeKind.Utc);

    public static Claim NewClaim(MarketDefinition? market = null, decimal amount = 1000m)
    {
        market ??= Sg;
        return Claim.Submit($"{market.Code}-2026-TEST0001", Claimant, market, ClaimType.Motor, "MOT-1", new DateOnly(2026, 11, 18), "Fictional test claim.", amount, Now);
    }

    /// <summary>Drives a new claim to the requested state via valid transitions only.</summary>
    public static Claim InStatus(ClaimStatus status, MarketDefinition? market = null)
    {
        market ??= Sg;
        var c = NewClaim(market);
        switch (status)
        {
            case ClaimStatus.Submitted: break;
            case ClaimStatus.Withdrawn: c.Withdraw(Claimant, Now); break;
            default:
                c.AssignTo(OfficerA, "Officer A", market.Code, Manager, UserRole.Manager, Now);
                if (status == ClaimStatus.PendingInformation) c.RequestInformation(OfficerA, "Please send photos.", Now);
                if (status is ClaimStatus.Approved or ClaimStatus.Settled) c.Approve(OfficerA, 900m, "Approved.", null, market, Now);
                if (status == ClaimStatus.Settled) c.Settle(OfficerA, UserRole.ClaimsOfficer, Now);
                if (status == ClaimStatus.Rejected) c.Reject(OfficerA, "Not covered.", null, Now);
                break;
        }
        Assert.Equal(status, c.Status);
        return c;
    }
}
