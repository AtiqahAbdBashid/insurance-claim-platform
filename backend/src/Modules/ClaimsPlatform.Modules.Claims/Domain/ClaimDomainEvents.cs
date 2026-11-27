using ClaimsPlatform.SharedKernel.Security;

namespace ClaimsPlatform.Modules.Claims.Domain;

/// <summary>
/// Facts raised by <see cref="Claim"/> when a business action succeeds. They are translated into the integration-event
/// contracts of ARCHITECTURE.md §9 and written to the transactional outbox in the same SaveChanges as the claim.
/// They never carry internal notes.
/// </summary>
public abstract record ClaimDomainEvent(Guid ActorUserId, UserRole ActorRole, DateTime OccurredAt);

public sealed record ClaimSubmittedEvent(Guid ActorUserId, UserRole ActorRole, DateTime OccurredAt, int CurrencyDecimals)
    : ClaimDomainEvent(ActorUserId, ActorRole, OccurredAt);

public sealed record ClaimAssignedEvent(Guid ActorUserId, UserRole ActorRole, DateTime OccurredAt, Guid OfficerId, Guid? PreviousOfficerId)
    : ClaimDomainEvent(ActorUserId, ActorRole, OccurredAt);

/// <summary>Raised for every status transition (submission creates the claim and raises <see cref="ClaimSubmittedEvent"/> only).</summary>
public sealed record ClaimStatusChangedEvent(Guid ActorUserId, UserRole ActorRole, DateTime OccurredAt, ClaimStatus FromStatus, ClaimStatus ToStatus)
    : ClaimDomainEvent(ActorUserId, ActorRole, OccurredAt);

/// <summary>Approve or reject. Carries the claimant-facing explanation only.</summary>
public sealed record ClaimDecisionMadeEvent(Guid ActorUserId, UserRole ActorRole, DateTime OccurredAt, ClaimStatus Decision,
    decimal? ApprovedAmount, int? CurrencyDecimals, string? DecisionExplanation)
    : ClaimDomainEvent(ActorUserId, ActorRole, OccurredAt);
