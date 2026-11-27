using ClaimsPlatform.SharedKernel.Errors;
using ClaimsPlatform.SharedKernel.Markets;
using ClaimsPlatform.SharedKernel.Money;
using ClaimsPlatform.SharedKernel.Security;

namespace ClaimsPlatform.Modules.Claims.Domain;

/// <summary>
/// Claim aggregate root. The only place lifecycle transitions (ARCHITECTURE.md §7, D7), amount invariants (§6.3),
/// audit entries (D8, §6.2) and domain events (§9) are produced. Every mutation increments <see cref="Version"/>
/// (concurrency token). Role/market authorisation is applied by the application layer before calling these methods;
/// the aggregate additionally guards ownership and assignee rules so they cannot be bypassed. Every guard runs before
/// any state change, so a rejected action leaves no state, audit entry or event behind.
/// </summary>
public sealed class Claim
{
    public const int MaxTextLength = 2000;
    public const int MaxPolicyNumberLength = 30;

    private readonly List<ClaimActivity> _activities = [];
    private readonly List<ClaimDomainEvent> _pendingEvents = [];

    private Claim() { } // EF Core

    public Guid Id { get; private set; }
    public string ClaimNumber { get; private set; } = string.Empty;
    public Guid ClaimantId { get; private set; }
    public ClaimType ClaimType { get; private set; }
    public string MarketCode { get; private set; } = string.Empty;
    public string CurrencyCode { get; private set; } = string.Empty;
    public string PolicyNumber { get; private set; } = string.Empty;
    public DateOnly IncidentDate { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public decimal ClaimedAmount { get; private set; }
    public decimal? ApprovedAmount { get; private set; }
    public ClaimStatus Status { get; private set; }
    public Guid? AssignedOfficerId { get; private set; }
    public string? DecisionExplanation { get; private set; }
    public DateTime SubmittedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime? DecidedAt { get; private set; }
    public DateTime? SettledAt { get; private set; }
    public int Version { get; private set; }

    public IReadOnlyList<ClaimActivity> Activities => _activities;

    /// <summary>Events raised since the last successful save; written to the outbox by the persistence layer.</summary>
    public IReadOnlyList<ClaimDomainEvent> PendingEvents => _pendingEvents;
    public void ClearPendingEvents() => _pendingEvents.Clear();

    public static Claim Submit(string claimNumber, Guid claimantId, MarketDefinition market, ClaimType claimType,
        string policyNumber, DateOnly incidentDate, string description, decimal claimedAmount, DateTime nowUtc)
    {
        if (!market.IsActive) throw new DomainValidationException($"Market '{market.Code}' is not accepting new claims.");
        RequireText(policyNumber, "Policy number", MaxPolicyNumberLength);
        RequireText(description, "Description", MaxTextLength);
        if (incidentDate > market.LocalDate(nowUtc)) throw new DomainValidationException("Incident date cannot be in the future.");
        MoneyRules.EnsureValid(claimedAmount, market.CurrencyDecimals, "Claimed amount");

        var claim = new Claim
        {
            Id = Guid.NewGuid(),
            ClaimNumber = claimNumber,
            ClaimantId = claimantId,
            ClaimType = claimType,
            MarketCode = market.Code,
            CurrencyCode = market.CurrencyCode, // snapshot (§6 notes); never accepted from the client
            PolicyNumber = policyNumber.Trim(),
            IncidentDate = incidentDate,
            Description = description.Trim(),
            ClaimedAmount = claimedAmount,
            Status = ClaimStatus.Submitted,
            SubmittedAt = nowUtc,
            UpdatedAt = nowUtc,
            Version = 1,
        };
        claim.Record(claimantId, UserRole.Claimant, ClaimActivityAction.Submitted, null, ClaimStatus.Submitted, null, ActivityVisibility.Public, nowUtc);
        claim._pendingEvents.Add(new ClaimSubmittedEvent(claimantId, UserRole.Claimant, nowUtc, market.CurrencyDecimals));
        return claim;
    }

    /// <summary>Assign (from Submitted → UnderReview) or reassign (UnderReview/PendingInformation, status unchanged).</summary>
    public void AssignTo(Guid officerId, string officerName, string officerMarketCode, Guid actorUserId, UserRole actorRole, DateTime nowUtc)
    {
        if (officerMarketCode != MarketCode) throw new DomainValidationException("The officer must belong to the claim's market.");

        if (Status == ClaimStatus.Submitted)
        {
            AssignedOfficerId = officerId;
            Transition(ClaimStatus.UnderReview, actorUserId, actorRole, nowUtc);
            Record(actorUserId, actorRole, ClaimActivityAction.Assigned, ClaimStatus.Submitted, ClaimStatus.UnderReview,
                $"Assigned to {officerName} ({officerId}).", ActivityVisibility.Internal, nowUtc);
            _pendingEvents.Add(new ClaimAssignedEvent(actorUserId, actorRole, nowUtc, officerId, null));
            return;
        }

        if (Status is not (ClaimStatus.UnderReview or ClaimStatus.PendingInformation))
            throw new InvalidClaimTransitionException(Status, ClaimAction.Reassign);
        if (actorRole != UserRole.Manager) throw new DomainForbiddenException("Only a manager can reassign a claim.");
        if (AssignedOfficerId == officerId) throw new DomainValidationException("The claim is already assigned to this officer.");

        var previous = AssignedOfficerId;
        AssignedOfficerId = officerId;
        Touch(nowUtc);
        Record(actorUserId, actorRole, ClaimActivityAction.Reassigned, Status, Status,
            $"Reassigned from officer {previous} to {officerName} ({officerId}).", ActivityVisibility.Internal, nowUtc);
        _pendingEvents.Add(new ClaimAssignedEvent(actorUserId, actorRole, nowUtc, officerId, previous));
    }

    public void RequestInformation(Guid officerId, string question, DateTime nowUtc)
    {
        EnsureStatus(ClaimAction.RequestInformation, ClaimStatus.UnderReview);
        EnsureAssignee(officerId);
        RequireText(question, "Question", MaxTextLength);
        Transition(ClaimStatus.PendingInformation, officerId, UserRole.ClaimsOfficer, nowUtc);
        Record(officerId, UserRole.ClaimsOfficer, ClaimActivityAction.InformationRequested, ClaimStatus.UnderReview,
            ClaimStatus.PendingInformation, question.Trim(), ActivityVisibility.Public, nowUtc);
    }

    /// <summary>Text-only response, only to an officer's request (D18).</summary>
    public void ProvideInformation(Guid claimantId, string response, DateTime nowUtc)
    {
        EnsureStatus(ClaimAction.Respond, ClaimStatus.PendingInformation);
        EnsureOwner(claimantId);
        RequireText(response, "Response", MaxTextLength);
        Transition(ClaimStatus.UnderReview, claimantId, UserRole.Claimant, nowUtc);
        Record(claimantId, UserRole.Claimant, ClaimActivityAction.InformationProvided, ClaimStatus.PendingInformation,
            ClaimStatus.UnderReview, response.Trim(), ActivityVisibility.Public, nowUtc);
    }

    public void Approve(Guid officerId, decimal approvedAmount, string? decisionExplanation, string? internalNotes, MarketDefinition market, DateTime nowUtc)
    {
        EnsureStatus(ClaimAction.Approve, ClaimStatus.UnderReview);
        EnsureAssignee(officerId);
        if (market.Code != MarketCode) throw new ArgumentException("Market definition does not match the claim.", nameof(market));
        MoneyRules.EnsureValid(approvedAmount, market.CurrencyDecimals, "Approved amount");
        if (approvedAmount > ClaimedAmount) throw new DomainValidationException("Approved amount cannot exceed the claimed amount.");
        var explanation = OptionalText(decisionExplanation, "Decision explanation");
        var notes = OptionalText(internalNotes, "Internal notes");

        ApprovedAmount = approvedAmount;
        DecisionExplanation = explanation;
        DecidedAt = nowUtc;
        Transition(ClaimStatus.Approved, officerId, UserRole.ClaimsOfficer, nowUtc);
        if (notes is not null) Record(officerId, UserRole.ClaimsOfficer, ClaimActivityAction.InternalNote, null, null, notes, ActivityVisibility.Internal, nowUtc);
        var summary = $"Approved {CurrencyCode} {MoneyRules.Format(approvedAmount, market.CurrencyDecimals)}." + (explanation is null ? "" : " " + explanation);
        Record(officerId, UserRole.ClaimsOfficer, ClaimActivityAction.Approved, ClaimStatus.UnderReview, ClaimStatus.Approved, summary, ActivityVisibility.Public, nowUtc);
        _pendingEvents.Add(new ClaimDecisionMadeEvent(officerId, UserRole.ClaimsOfficer, nowUtc, ClaimStatus.Approved, approvedAmount, market.CurrencyDecimals, explanation));
    }

    public void Reject(Guid officerId, string decisionExplanation, string? internalNotes, DateTime nowUtc)
    {
        EnsureStatus(ClaimAction.Reject, ClaimStatus.UnderReview);
        EnsureAssignee(officerId);
        RequireText(decisionExplanation, "Decision explanation", MaxTextLength);
        var notes = OptionalText(internalNotes, "Internal notes");

        DecisionExplanation = decisionExplanation.Trim();
        DecidedAt = nowUtc;
        Transition(ClaimStatus.Rejected, officerId, UserRole.ClaimsOfficer, nowUtc);
        if (notes is not null) Record(officerId, UserRole.ClaimsOfficer, ClaimActivityAction.InternalNote, null, null, notes, ActivityVisibility.Internal, nowUtc);
        Record(officerId, UserRole.ClaimsOfficer, ClaimActivityAction.Rejected, ClaimStatus.UnderReview, ClaimStatus.Rejected, DecisionExplanation, ActivityVisibility.Public, nowUtc);
        _pendingEvents.Add(new ClaimDecisionMadeEvent(officerId, UserRole.ClaimsOfficer, nowUtc, ClaimStatus.Rejected, null, null, DecisionExplanation));
    }

    /// <summary>Approved → Settled by the assigned officer, or a manager (whose market authorisation is checked by the caller).</summary>
    public void Settle(Guid actorUserId, UserRole actorRole, DateTime nowUtc)
    {
        EnsureStatus(ClaimAction.Settle, ClaimStatus.Approved);
        if (actorRole != UserRole.Manager) EnsureAssignee(actorUserId);
        SettledAt = nowUtc;
        Transition(ClaimStatus.Settled, actorUserId, actorRole, nowUtc);
        Record(actorUserId, actorRole, ClaimActivityAction.Settled, ClaimStatus.Approved, ClaimStatus.Settled, null, ActivityVisibility.Public, nowUtc);
    }

    /// <summary>Owning claimant only, never after a decision (§7.2).</summary>
    public void Withdraw(Guid claimantId, DateTime nowUtc)
    {
        EnsureStatus(ClaimAction.Withdraw, ClaimStatus.Submitted, ClaimStatus.UnderReview, ClaimStatus.PendingInformation);
        EnsureOwner(claimantId);
        var from = Status;
        Transition(ClaimStatus.Withdrawn, claimantId, UserRole.Claimant, nowUtc);
        Record(claimantId, UserRole.Claimant, ClaimActivityAction.Withdrawn, from, ClaimStatus.Withdrawn, null, ActivityVisibility.Public, nowUtc);
    }

    private void EnsureStatus(ClaimAction action, params ClaimStatus[] allowed)
    {
        if (!allowed.Contains(Status)) throw new InvalidClaimTransitionException(Status, action);
    }

    private void EnsureAssignee(Guid officerId)
    {
        if (AssignedOfficerId != officerId) throw new DomainForbiddenException("Only the assigned officer can perform this action.");
    }

    private void EnsureOwner(Guid claimantId)
    {
        if (ClaimantId != claimantId) throw new DomainForbiddenException("Only the claimant who submitted this claim can perform this action.");
    }

    private void Transition(ClaimStatus to, Guid actorUserId, UserRole actorRole, DateTime nowUtc)
    {
        var from = Status;
        Status = to;
        Touch(nowUtc);
        _pendingEvents.Add(new ClaimStatusChangedEvent(actorUserId, actorRole, nowUtc, from, to));
    }

    private void Touch(DateTime nowUtc)
    {
        UpdatedAt = nowUtc;
        Version++;
    }

    private void Record(Guid actor, UserRole role, ClaimActivityAction action, ClaimStatus? from, ClaimStatus? to,
        string? notes, ActivityVisibility visibility, DateTime nowUtc) =>
        _activities.Add(new ClaimActivity(Id, actor, role, action, from, to, notes, visibility, nowUtc));

    private static void RequireText(string? value, string field, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new DomainValidationException($"{field} is required.");
        if (value.Trim().Length > max) throw new DomainValidationException($"{field} must be at most {max} characters.");
    }

    private static string? OptionalText(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        RequireText(value, field, MaxTextLength);
        return value.Trim();
    }
}
