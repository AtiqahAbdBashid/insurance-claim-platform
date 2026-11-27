using ClaimsPlatform.Modules.Claims.Contracts;
using ClaimsPlatform.Modules.Claims.Domain;
using ClaimsPlatform.SharedKernel.Errors;
using ClaimsPlatform.SharedKernel.Security;
using static ClaimsPlatform.Claims.Tests.TestData;

namespace ClaimsPlatform.Claims.Tests;

/// <summary>Domain events feed the transactional outbox (§9). Failed actions must raise nothing.</summary>
public sealed class ClaimDomainEventTests
{
    private static string[] Types(Claim c) => c.PendingEvents.Select(e => e.GetType().Name).ToArray();

    [Fact]
    public void Each_action_raises_the_contracted_events()
    {
        var c = NewClaim();
        Assert.Equal(["ClaimSubmittedEvent"], Types(c));

        c.ClearPendingEvents();
        c.AssignTo(OfficerA, "A", "SG", Manager, UserRole.Manager, Now);
        Assert.Equal(["ClaimStatusChangedEvent", "ClaimAssignedEvent"], Types(c));

        c.ClearPendingEvents();
        c.AssignTo(OfficerB, "B", "SG", Manager, UserRole.Manager, Now); // reassignment: no status change
        var assigned = Assert.IsType<ClaimAssignedEvent>(Assert.Single(c.PendingEvents));
        Assert.Equal((OfficerB, (Guid?)OfficerA), (assigned.OfficerId, assigned.PreviousOfficerId));

        c.ClearPendingEvents();
        c.Approve(OfficerB, 250.5m, "Approved.", "Secret internal reasoning.", Sg, Now);
        Assert.Equal(["ClaimStatusChangedEvent", "ClaimDecisionMadeEvent"], Types(c));
        var decision = c.PendingEvents.OfType<ClaimDecisionMadeEvent>().Single();
        Assert.Equal((ClaimStatus.Approved, (decimal?)250.5m, "Approved."), (decision.Decision, decision.ApprovedAmount, decision.DecisionExplanation));

        c.ClearPendingEvents();
        c.Settle(OfficerB, UserRole.ClaimsOfficer, Now);
        var settled = Assert.IsType<ClaimStatusChangedEvent>(Assert.Single(c.PendingEvents));
        Assert.Equal((ClaimStatus.Approved, ClaimStatus.Settled), (settled.FromStatus, settled.ToStatus));
    }

    [Fact]
    public void Failed_actions_raise_no_events_and_no_activities()
    {
        var c = InStatus(ClaimStatus.UnderReview);
        c.ClearPendingEvents();
        var activities = c.Activities.Count;

        Assert.Throws<InvalidClaimTransitionException>(() => c.Settle(OfficerA, UserRole.ClaimsOfficer, Now));
        Assert.Throws<DomainForbiddenException>(() => c.Approve(OfficerB, 10m, null, null, Sg, Now));
        Assert.Throws<DomainValidationException>(() => c.Approve(OfficerA, 99999m, null, null, Sg, Now));
        Assert.Throws<DomainValidationException>(() => c.Reject(OfficerA, " ", "note", Now));

        Assert.Empty(c.PendingEvents);
        Assert.Equal(activities, c.Activities.Count);
        Assert.Equal(ClaimStatus.UnderReview, c.Status);
    }

    [Fact]
    public void Integration_payloads_use_decimal_strings_and_never_contain_internal_notes()
    {
        var c = InStatus(ClaimStatus.UnderReview);
        c.ClearPendingEvents();
        c.Approve(OfficerA, 900.5m, "Approved after inspection.", "Adjuster suspects an inflated quote.", Sg, Now);

        var outbox = c.PendingEvents.Select(e => ClaimIntegrationEvents.ToOutbox(c, e)).ToList();
        var decision = outbox.Single(o => o.EventType == "ClaimDecisionMade");
        Assert.Contains("\"approvedAmount\":\"900.50\"", decision.Payload);
        Assert.Contains("\"currencyCode\":\"SGD\"", decision.Payload);
        Assert.Contains("\"claimNumber\":\"SG-2026-TEST0001\"", decision.Payload);
        Assert.Contains("\"schemaVersion\":1", decision.Payload);
        Assert.All(outbox, o => Assert.DoesNotContain("inflated", o.Payload));
        Assert.Equal(outbox.Count, outbox.Select(o => o.EventId).Distinct().Count());
    }
}
