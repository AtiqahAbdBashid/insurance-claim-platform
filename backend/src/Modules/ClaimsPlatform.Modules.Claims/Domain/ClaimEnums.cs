namespace ClaimsPlatform.Modules.Claims.Domain;

public enum ClaimType { Motor, Property }

/// <summary>Lifecycle states (ARCHITECTURE.md §7.1). Terminal: Settled, Rejected, Withdrawn.</summary>
public enum ClaimStatus
{
    Submitted,
    UnderReview,
    PendingInformation,
    Approved,
    Settled,
    Rejected,
    Withdrawn,
}

/// <summary>Activity actions and their visibility rules are defined in ARCHITECTURE.md §6.2.</summary>
public enum ClaimActivityAction
{
    Submitted,
    Assigned,
    Reassigned,
    InformationRequested,
    InformationProvided,
    Approved,
    Rejected,
    InternalNote,
    Withdrawn,
    Settled,
}

public enum ActivityVisibility { Public, Internal }

/// <summary>Business actions on a claim; used for transition errors and the §7.2 matrix tests.</summary>
public enum ClaimAction { Assign, Reassign, RequestInformation, Respond, Approve, Reject, Settle, Withdraw }

public static class ClaimStatusExtensions
{
    public static bool IsTerminal(this ClaimStatus status) =>
        status is ClaimStatus.Settled or ClaimStatus.Rejected or ClaimStatus.Withdrawn;
}
