using ClaimsPlatform.SharedKernel.Errors;

namespace ClaimsPlatform.Modules.Claims.Domain;

/// <summary>Raised when an action is not valid from the claim's current state (§7.2).</summary>
public sealed class InvalidClaimTransitionException(ClaimStatus from, ClaimAction action)
    : DomainConflictException($"Cannot {action} a claim that is {from}.")
{
    public ClaimStatus From { get; } = from;
    public ClaimAction Action { get; } = action;
}

/// <summary>All bounded claim-reference attempts collided (§6.1). Treated as an unexpected failure.</summary>
public sealed class ClaimReferenceGenerationException(int attempts)
    : Exception($"Could not generate a unique claim reference after {attempts} attempts.");
