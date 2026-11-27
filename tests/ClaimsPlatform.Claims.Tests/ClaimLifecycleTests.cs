using ClaimsPlatform.Modules.Claims.Domain;
using ClaimsPlatform.SharedKernel.Errors;
using ClaimsPlatform.SharedKernel.Security;
using static ClaimsPlatform.Claims.Tests.TestData;

namespace ClaimsPlatform.Claims.Tests;

/// <summary>Exhaustive check of the ARCHITECTURE.md §7.2 transition matrix: every state × every action.</summary>
public sealed class ClaimLifecycleTests
{
    // Assign and Reassign share one domain operation (AssignTo), as they share one API endpoint (§8.2).
    private static readonly Dictionary<(ClaimStatus, ClaimAction), ClaimStatus> Valid = new()
    {
        [(ClaimStatus.Submitted, ClaimAction.Assign)] = ClaimStatus.UnderReview,
        [(ClaimStatus.UnderReview, ClaimAction.Assign)] = ClaimStatus.UnderReview,
        [(ClaimStatus.PendingInformation, ClaimAction.Assign)] = ClaimStatus.PendingInformation,
        [(ClaimStatus.UnderReview, ClaimAction.RequestInformation)] = ClaimStatus.PendingInformation,
        [(ClaimStatus.PendingInformation, ClaimAction.Respond)] = ClaimStatus.UnderReview,
        [(ClaimStatus.UnderReview, ClaimAction.Approve)] = ClaimStatus.Approved,
        [(ClaimStatus.UnderReview, ClaimAction.Reject)] = ClaimStatus.Rejected,
        [(ClaimStatus.Approved, ClaimAction.Settle)] = ClaimStatus.Settled,
        [(ClaimStatus.Submitted, ClaimAction.Withdraw)] = ClaimStatus.Withdrawn,
        [(ClaimStatus.UnderReview, ClaimAction.Withdraw)] = ClaimStatus.Withdrawn,
        [(ClaimStatus.PendingInformation, ClaimAction.Withdraw)] = ClaimStatus.Withdrawn,
    };

    private static readonly ClaimAction[] Actions =
        [ClaimAction.Assign, ClaimAction.RequestInformation, ClaimAction.Respond, ClaimAction.Approve, ClaimAction.Reject, ClaimAction.Settle, ClaimAction.Withdraw];

    public static TheoryData<ClaimStatus, ClaimAction> AllPairs()
    {
        var data = new TheoryData<ClaimStatus, ClaimAction>();
        foreach (var s in Enum.GetValues<ClaimStatus>()) foreach (var a in Actions) data.Add(s, a);
        return data;
    }

    [Theory]
    [MemberData(nameof(AllPairs))]
    public void Transition_matrix_is_enforced(ClaimStatus from, ClaimAction action)
    {
        var claim = InStatus(from);
        var versionBefore = claim.Version;
        var activitiesBefore = claim.Activities.Count;

        if (Valid.TryGetValue((from, action), out var expected))
        {
            Perform(claim, action);
            Assert.Equal(expected, claim.Status);
            Assert.True(claim.Version > versionBefore);
            Assert.True(claim.Activities.Count > activitiesBefore);
        }
        else
        {
            var ex = Assert.Throws<InvalidClaimTransitionException>(() => Perform(claim, action));
            Assert.Equal(from, ex.From);
            Assert.Equal(from, claim.Status);
            Assert.Equal(versionBefore, claim.Version);
            Assert.Equal(activitiesBefore, claim.Activities.Count);
        }
    }

    [Theory]
    [InlineData(ClaimStatus.Settled)]
    [InlineData(ClaimStatus.Rejected)]
    [InlineData(ClaimStatus.Withdrawn)]
    public void Terminal_states_allow_no_action(ClaimStatus status)
    {
        Assert.True(status.IsTerminal());
        foreach (var action in Actions)
            Assert.Throws<InvalidClaimTransitionException>(() => Perform(InStatus(status), action));
    }

    [Fact]
    public void Approved_is_not_terminal() => Assert.False(ClaimStatus.Approved.IsTerminal());

    [Theory]
    [InlineData(ClaimStatus.Submitted)]
    [InlineData(ClaimStatus.UnderReview)]
    [InlineData(ClaimStatus.PendingInformation)]
    public void Only_the_owning_claimant_can_withdraw(ClaimStatus status) =>
        Assert.Throws<DomainForbiddenException>(() => InStatus(status).Withdraw(OtherClaimant, Now));

    [Fact]
    public void Only_the_owning_claimant_can_respond() =>
        Assert.Throws<DomainForbiddenException>(() => InStatus(ClaimStatus.PendingInformation).ProvideInformation(OtherClaimant, "Here you go.", Now));

    [Fact]
    public void Only_the_assignee_can_decide()
    {
        Assert.Throws<DomainForbiddenException>(() => InStatus(ClaimStatus.UnderReview).Approve(OfficerB, 10m, null, null, Sg, Now));
        Assert.Throws<DomainForbiddenException>(() => InStatus(ClaimStatus.UnderReview).Reject(OfficerB, "No.", null, Now));
        Assert.Throws<DomainForbiddenException>(() => InStatus(ClaimStatus.UnderReview).RequestInformation(OfficerB, "?", Now));
        Assert.Throws<DomainForbiddenException>(() => InStatus(ClaimStatus.Approved).Settle(OfficerB, UserRole.ClaimsOfficer, Now));
    }

    [Fact]
    public void Manager_can_settle_without_being_assignee()
    {
        var claim = InStatus(ClaimStatus.Approved);
        claim.Settle(Manager, UserRole.Manager, Now);
        Assert.Equal(ClaimStatus.Settled, claim.Status);
        Assert.NotNull(claim.SettledAt);
    }

    [Fact]
    public void Reassignment_rules()
    {
        Assert.Throws<DomainForbiddenException>(() => InStatus(ClaimStatus.UnderReview).AssignTo(OfficerB, "B", "SG", OfficerA, UserRole.ClaimsOfficer, Now));
        Assert.Throws<DomainValidationException>(() => InStatus(ClaimStatus.UnderReview).AssignTo(OfficerA, "A", "SG", Manager, UserRole.Manager, Now));
        Assert.Throws<DomainValidationException>(() => NewClaim().AssignTo(OfficerA, "A", "MY", Manager, UserRole.Manager, Now));

        var claim = InStatus(ClaimStatus.UnderReview);
        claim.AssignTo(OfficerB, "Officer B", "SG", Manager, UserRole.Manager, Now);
        Assert.Equal(OfficerB, claim.AssignedOfficerId);
        Assert.Equal(ClaimActivityAction.Reassigned, claim.Activities[^1].Action);
    }

    [Fact]
    public void Officer_can_self_assign_a_submitted_claim()
    {
        var claim = NewClaim();
        claim.AssignTo(OfficerA, "Officer A", "SG", OfficerA, UserRole.ClaimsOfficer, Now);
        Assert.Equal(ClaimStatus.UnderReview, claim.Status);
    }

    private static void Perform(Claim c, ClaimAction action)
    {
        switch (action)
        {
            case ClaimAction.Assign:
                c.AssignTo(c.Status == ClaimStatus.Submitted ? OfficerA : OfficerB, "Officer", "SG", Manager, UserRole.Manager, Now); break;
            case ClaimAction.RequestInformation: c.RequestInformation(OfficerA, "Please send the police report.", Now); break;
            case ClaimAction.Respond: c.ProvideInformation(Claimant, "Report reference ABC-123.", Now); break;
            case ClaimAction.Approve: c.Approve(OfficerA, 500m, "Approved.", null, Sg, Now); break;
            case ClaimAction.Reject: c.Reject(OfficerA, "Not covered.", null, Now); break;
            case ClaimAction.Settle: c.Settle(OfficerA, UserRole.ClaimsOfficer, Now); break;
            case ClaimAction.Withdraw: c.Withdraw(Claimant, Now); break;
            default: throw new ArgumentOutOfRangeException(nameof(action));
        }
    }
}
