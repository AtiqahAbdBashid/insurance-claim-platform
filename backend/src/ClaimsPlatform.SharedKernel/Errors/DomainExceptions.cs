namespace ClaimsPlatform.SharedKernel.Errors;

/// <summary>Base for expected business-rule failures. Transport-agnostic: the API layer maps these to responses.</summary>
public abstract class DomainException(string message) : Exception(message);

/// <summary>Invalid input or a violated invariant.</summary>
public sealed class DomainValidationException(string message) : DomainException(message);

/// <summary>The operation is not valid in the current state.</summary>
public class DomainConflictException(string message) : DomainException(message);

/// <summary>The actor is not permitted to perform this action on this resource.</summary>
public sealed class DomainForbiddenException(string message) : DomainException(message);

/// <summary>The resource does not exist or is outside the caller's access scope; both cases look identical to the caller.</summary>
public sealed class ResourceNotFoundException(string resource) : Exception($"{resource} was not found.");

/// <summary>One or more request fields are invalid; carries field-level messages.</summary>
public sealed class RequestValidationException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("One or more fields are invalid.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;

    public static RequestValidationException For(string field, string message) => new(new Dictionary<string, string[]> { [field] = [message] });
}

/// <summary>The caller's copy of the resource is out of date (optimistic concurrency, §8).</summary>
public sealed class StaleVersionException(int expected, int actual)
    : DomainConflictException($"The claim has changed (version {actual}, request used {expected}). Reload and try again.");
