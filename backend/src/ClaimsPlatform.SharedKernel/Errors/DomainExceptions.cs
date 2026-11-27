namespace ClaimsPlatform.SharedKernel.Errors;

/// <summary>Base for expected business-rule failures. Transport-agnostic: the API layer maps these to responses.</summary>
public abstract class DomainException(string message) : Exception(message);

/// <summary>Invalid input or a violated invariant.</summary>
public sealed class DomainValidationException(string message) : DomainException(message);

/// <summary>The operation is not valid in the current state.</summary>
public class DomainConflictException(string message) : DomainException(message);

/// <summary>The actor is not permitted to perform this action on this resource.</summary>
public sealed class DomainForbiddenException(string message) : DomainException(message);
