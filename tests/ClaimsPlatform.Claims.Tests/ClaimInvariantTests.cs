using System.Text.RegularExpressions;
using ClaimsPlatform.Modules.Claims.Domain;
using ClaimsPlatform.Modules.Claims.Persistence;
using ClaimsPlatform.SharedKernel.Errors;
using ClaimsPlatform.SharedKernel.Markets;
using ClaimsPlatform.SharedKernel.Security;
using static ClaimsPlatform.Claims.Tests.TestData;

namespace ClaimsPlatform.Claims.Tests;

public sealed class ClaimInvariantTests
{
    [Fact]
    public void Submit_snapshots_currency_from_market_and_records_public_activity()
    {
        var c = NewClaim();
        Assert.Equal("SGD", c.CurrencyCode);
        Assert.Equal(ClaimStatus.Submitted, c.Status);
        Assert.Equal(1, c.Version);
        var a = Assert.Single(c.Activities);
        Assert.Equal((ClaimActivityAction.Submitted, ActivityVisibility.Public), (a.Action, a.Visibility));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("10.001")] // 3 dp for a 2-dp currency
    [InlineData("100000000000000")] // 15 integer digits
    public void Submit_rejects_invalid_amounts(string amount) =>
        Assert.Throws<DomainValidationException>(() => NewClaim(amount: decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void Currency_precision_is_per_market()
    {
        Assert.Throws<DomainValidationException>(() => NewClaim(ZeroDecimals, 100.5m));
        Assert.Equal(100m, NewClaim(ZeroDecimals, 100m).ClaimedAmount);
        Assert.Equal(10.125m, NewClaim(ThreeDecimals, 10.125m).ClaimedAmount);
        Assert.Throws<DomainValidationException>(() => NewClaim(ThreeDecimals, 10.1255m));
        Assert.Equal(4200.50m, NewClaim(Sg, 4200.50m).ClaimedAmount); // trailing zero is value-equivalent
    }

    [Fact]
    public void Incident_date_cannot_be_in_the_future_in_the_markets_time_zone()
    {
        var utcEvening = new DateTime(2026, 11, 27, 17, 0, 0, DateTimeKind.Utc); // already 28 Nov 01:00 in Singapore
        var nov28 = new DateOnly(2026, 11, 28);
        var sg = Claim.Submit("SG-2026-TZ000001", Claimant, Sg, ClaimType.Motor, "P", nov28, "d", 10m, utcEvening);
        Assert.Equal(nov28, sg.IncidentDate);
        Assert.Throws<DomainValidationException>(() =>
            Claim.Submit("ZZ-2026-TZ000001", Claimant, ZeroDecimals, ClaimType.Motor, "P", nov28, "d", 10m, utcEvening)); // still 27 Nov in UTC
    }

    [Fact]
    public void Inactive_market_rejects_new_claims() =>
        Assert.Throws<DomainValidationException>(() => NewClaim(Sg with { IsActive = false }));

    [Fact]
    public void Text_fields_are_required_and_bounded()
    {
        Assert.Throws<DomainValidationException>(() => Claim.Submit("SG-2026-X", Claimant, Sg, ClaimType.Motor, " ", new DateOnly(2026, 11, 1), "d", 1m, Now));
        Assert.Throws<DomainValidationException>(() => Claim.Submit("SG-2026-X", Claimant, Sg, ClaimType.Motor, "P", new DateOnly(2026, 11, 1), new string('x', 2001), 1m, Now));
        Assert.Throws<DomainValidationException>(() => InStatus(ClaimStatus.PendingInformation).ProvideInformation(Claimant, "", Now));
        Assert.Throws<DomainValidationException>(() => InStatus(ClaimStatus.UnderReview).Reject(OfficerA, "  ", null, Now));
    }

    [Theory]
    [InlineData("1000.01")] // more than claimed (1000)
    [InlineData("0")]
    [InlineData("12.345")]
    public void Approve_enforces_amount_rules(string amount) =>
        Assert.Throws<DomainValidationException>(() =>
            InStatus(ClaimStatus.UnderReview).Approve(OfficerA, decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), null, null, Sg, Now));

    [Fact]
    public void Approve_up_to_the_claimed_amount_is_allowed()
    {
        var c = InStatus(ClaimStatus.UnderReview);
        c.Approve(OfficerA, 1000m, null, null, Sg, Now);
        Assert.Equal(1000m, c.ApprovedAmount);
    }

    [Fact]
    public void Decision_explanation_and_internal_notes_are_kept_separate()
    {
        var c = InStatus(ClaimStatus.UnderReview);
        c.Approve(OfficerA, 750.5m, "Approved after inspection.", "Adjuster suspects inflated quote.", Sg, Now);

        Assert.Equal("Approved after inspection.", c.DecisionExplanation);
        var note = c.Activities.Single(a => a.Action == ClaimActivityAction.InternalNote);
        var decision = c.Activities.Single(a => a.Action == ClaimActivityAction.Approved);
        Assert.Equal(ActivityVisibility.Internal, note.Visibility);
        Assert.Equal(ActivityVisibility.Public, decision.Visibility);
        Assert.Equal("Approved SGD 750.50. Approved after inspection.", decision.Notes);
        Assert.DoesNotContain("inflated", decision.Notes!);
        Assert.DoesNotContain("inflated", c.DecisionExplanation!);
    }

    [Fact]
    public void Assignment_history_is_internal()
    {
        var c = InStatus(ClaimStatus.UnderReview);
        c.AssignTo(OfficerB, "Officer B", "SG", Manager, UserRole.Manager, Now);
        Assert.All(c.Activities.Where(a => a.Action is ClaimActivityAction.Assigned or ClaimActivityAction.Reassigned),
            a => Assert.Equal(ActivityVisibility.Internal, a.Visibility));
    }

    [Fact]
    public void Claimant_scope_never_includes_internal_activities()
    {
        var c = InStatus(ClaimStatus.UnderReview);
        c.Reject(OfficerA, "Not covered.", "Internal reasoning.", Now);
        var claimant = new MarketAccessScope(Claimant, UserRole.Claimant, ["SG"]);
        var officer = new MarketAccessScope(OfficerA, UserRole.ClaimsOfficer, ["SG"]);

        Assert.All(c.Activities.VisibleTo(claimant), a => Assert.Equal(ActivityVisibility.Public, a.Visibility));
        Assert.Contains(c.Activities.VisibleTo(officer), a => a.Visibility == ActivityVisibility.Internal);
    }

    [Fact]
    public void Query_scope_isolates_claimants_and_limits_staff_to_authorised_markets()
    {
        var mine = NewClaim();
        var someoneElses = Claim.Submit("SG-2026-OTHER001", OtherClaimant, Sg, ClaimType.Motor, "P", new DateOnly(2026, 11, 1), "d", 5m, Now);
        var my = new MarketDefinition { Code = "MY", Name = "Malaysia", CurrencyCode = "MYR", CurrencyDecimals = 2, TimeZone = "Asia/Kuala_Lumpur" };
        var malaysian = Claim.Submit("MY-2026-OTHER001", OtherClaimant, my, ClaimType.Motor, "P", new DateOnly(2026, 11, 1), "d", 5m, Now);
        var all = new[] { mine, someoneElses, malaysian }.AsQueryable();

        Assert.Equal([mine], all.ApplyScope(new MarketAccessScope(Claimant, UserRole.Claimant, ["SG"])).ToList());
        Assert.Equal([mine, someoneElses], all.ApplyScope(new MarketAccessScope(OfficerA, UserRole.ClaimsOfficer, ["SG"])).ToList());
        Assert.Equal(3, all.ApplyScope(new MarketAccessScope(Manager, UserRole.Manager, ["SG", "MY"])).Count());
    }

    [Fact]
    public void Reference_format_uses_market_code_local_year_and_crockford_alphabet()
    {
        var pattern = new Regex("^SG-2027-[0-9A-HJKMNP-TV-Z]{8}$");
        var newYearInSingapore = new DateTime(2026, 12, 31, 17, 0, 0, DateTimeKind.Utc); // 1 Jan 2027 01:00 SGT
        var refs = Enumerable.Range(0, 200).Select(_ => ClaimReferenceGenerator.Generate(Sg, newYearInSingapore)).ToList();
        Assert.All(refs, r => Assert.Matches(pattern, r));
        Assert.True(refs.Distinct().Count() > 195);
        Assert.DoesNotContain(ClaimReferenceGenerator.Alphabet, ch => "ILOU".Contains(ch));
    }
}
