using System.Text.Json.Serialization;
using ClaimsPlatform.Modules.Claims.Domain;

namespace ClaimsPlatform.Modules.Claims.Application;

// Request/response contracts (ARCHITECTURE.md §8.2). Amounts are decimal strings; `version` is required on commands.
// Request fields are nullable so missing values become field-level 400s instead of binding failures.

public sealed record SubmitClaimRequest(ClaimType? ClaimType, string? PolicyNumber, DateOnly? IncidentDate, string? Description, string? ClaimedAmount);
public sealed record AssignClaimRequest(Guid? OfficerId, int? Version);
public sealed record MessageRequest(string? Message, int? Version);
public sealed record ApproveClaimRequest(string? ApprovedAmount, string? DecisionExplanation, string? InternalNotes, int? Version);
public sealed record RejectClaimRequest(string? DecisionExplanation, string? InternalNotes, int? Version);
public sealed record VersionRequest(int? Version);

public sealed record ClaimListQuery(string? Market, string? Status, string? ClaimType, string? AssignedTo, string? Search, int? Page, int? PageSize);

public sealed record MarketRef(string Code, string Name);
public sealed record PersonRef(Guid Id, string FullName);

/// <summary>Claim view. Staff-only fields (claimant, assignedOfficer) are omitted entirely for claimants (D21).</summary>
public sealed record ClaimResponse(
    Guid Id, string ClaimNumber, ClaimType ClaimType, MarketRef Market, string CurrencyCode,
    string ClaimedAmount, string? ApprovedAmount, ClaimStatus Status, string PolicyNumber, DateOnly IncidentDate,
    string Description, string? DecisionExplanation,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PersonRef? Claimant,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PersonRef? AssignedOfficer,
    DateTime SubmittedAt, DateTime UpdatedAt, DateTime? DecidedAt, DateTime? SettledAt, int Version);

public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

/// <summary>Activity actor. Claimants only ever receive role + displayName ("You" / "Claims team"); never staff ids or names.</summary>
public sealed record ActivityActor(
    string Role, string DisplayName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? UserId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FullName);

public sealed record ClaimActivityResponse(
    Guid Id, ClaimActivityAction Action, ClaimStatus? FromStatus, ClaimStatus? ToStatus, string? Notes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ActivityVisibility? Visibility,
    ActivityActor Actor, DateTime OccurredAt);

public sealed record OfficerResponse(Guid Id, string FullName, string MarketCode);
