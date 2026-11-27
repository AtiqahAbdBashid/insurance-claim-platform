using ClaimsPlatform.SharedKernel.Security;

namespace ClaimsPlatform.Modules.Claims.Domain;

/// <summary>Append-only audit entry (D8). Created only by <see cref="Claim"/>; no update or delete paths exist.</summary>
public sealed class ClaimActivity
{
    private ClaimActivity() { } // EF Core

    internal ClaimActivity(Guid claimId, Guid actorUserId, UserRole actorRole, ClaimActivityAction action,
        ClaimStatus? fromStatus, ClaimStatus? toStatus, string? notes, ActivityVisibility visibility, DateTime occurredAtUtc)
    {
        Id = Guid.NewGuid();
        ClaimId = claimId;
        ActorUserId = actorUserId;
        ActorRole = actorRole;
        Action = action;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        Notes = notes;
        Visibility = visibility;
        OccurredAt = occurredAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid ClaimId { get; private set; }
    public Guid ActorUserId { get; private set; }
    public UserRole ActorRole { get; private set; }
    public ClaimActivityAction Action { get; private set; }
    public ClaimStatus? FromStatus { get; private set; }
    public ClaimStatus? ToStatus { get; private set; }
    public string? Notes { get; private set; }
    public ActivityVisibility Visibility { get; private set; }
    public DateTime OccurredAt { get; private set; }
}
