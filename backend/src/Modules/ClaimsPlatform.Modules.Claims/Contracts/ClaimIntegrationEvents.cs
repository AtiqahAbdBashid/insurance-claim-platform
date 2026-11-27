using System.Text.Json;
using System.Text.Json.Serialization;
using ClaimsPlatform.Modules.Claims.Domain;
using ClaimsPlatform.SharedKernel.Money;

namespace ClaimsPlatform.Modules.Claims.Contracts;

// Integration event contracts (ARCHITECTURE.md §9). Topic claims.lifecycle.v1, key = claimId, schemaVersion 1.
// Monetary values are decimal strings with currencyCode. Internal notes are never included.

public sealed record EventActor(Guid UserId, string Role);

public sealed record ClaimEventEnvelope<TData>(Guid EventId, string EventType, int SchemaVersion, DateTime OccurredAt,
    string Market, Guid ClaimId, string ClaimNumber, EventActor Actor, TData Data);

public sealed record ClaimSubmittedData(ClaimType ClaimType, string PolicyNumber, string ClaimedAmount, string CurrencyCode, DateOnly IncidentDate);
public sealed record ClaimAssignedData(Guid OfficerId, Guid? PreviousOfficerId);
public sealed record ClaimStatusChangedData(ClaimStatus FromStatus, ClaimStatus ToStatus);
public sealed record ClaimDecisionMadeData(string Decision, string? ApprovedAmount, string CurrencyCode, string? DecisionExplanation);

/// <summary>A serialised event ready to be stored as an outbox row.</summary>
public sealed record OutboxEnvelope(Guid EventId, string EventType, string MarketCode, Guid AggregateId, DateTime OccurredAt, string Payload);

public static class ClaimIntegrationEvents
{
    public const string Topic = "claims.lifecycle.v1";
    public const int SchemaVersion = 1;

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static OutboxEnvelope ToOutbox(Claim claim, ClaimDomainEvent e) => e switch
    {
        ClaimSubmittedEvent s => Build(claim, e, "ClaimSubmitted", new ClaimSubmittedData(claim.ClaimType, claim.PolicyNumber,
            MoneyRules.Format(claim.ClaimedAmount, s.CurrencyDecimals), claim.CurrencyCode, claim.IncidentDate)),
        ClaimAssignedEvent a => Build(claim, e, "ClaimAssigned", new ClaimAssignedData(a.OfficerId, a.PreviousOfficerId)),
        ClaimStatusChangedEvent c => Build(claim, e, "ClaimStatusChanged", new ClaimStatusChangedData(c.FromStatus, c.ToStatus)),
        ClaimDecisionMadeEvent d => Build(claim, e, "ClaimDecisionMade", new ClaimDecisionMadeData(d.Decision.ToString(),
            d.ApprovedAmount is { } amount ? MoneyRules.Format(amount, d.CurrencyDecimals!.Value) : null, claim.CurrencyCode, d.DecisionExplanation)),
        _ => throw new NotSupportedException($"No integration contract for {e.GetType().Name}."),
    };

    private static OutboxEnvelope Build<TData>(Claim claim, ClaimDomainEvent e, string type, TData data)
    {
        var id = Guid.NewGuid();
        var envelope = new ClaimEventEnvelope<TData>(id, type, SchemaVersion, e.OccurredAt, claim.MarketCode, claim.Id, claim.ClaimNumber,
            new EventActor(e.ActorUserId, e.ActorRole.ToString()), data);
        return new OutboxEnvelope(id, type, claim.MarketCode, claim.Id, e.OccurredAt, JsonSerializer.Serialize(envelope, JsonOptions));
    }
}
