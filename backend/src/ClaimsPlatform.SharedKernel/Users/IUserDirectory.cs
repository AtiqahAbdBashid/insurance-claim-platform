using ClaimsPlatform.SharedKernel.Security;

namespace ClaimsPlatform.SharedKernel.Users;

public sealed record UserSummary(Guid Id, string FullName, UserRole Role, string MarketCode, bool IsActive);

/// <summary>Read-only user lookups owned by the Identity module and consumed by other modules (§3).</summary>
public interface IUserDirectory
{
    Task<UserSummary?> FindAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, UserSummary>> FindManyAsync(IEnumerable<Guid> ids, CancellationToken ct = default);
    Task<IReadOnlyList<UserSummary>> ListActiveOfficersAsync(IReadOnlyCollection<string> marketCodes, CancellationToken ct = default);
    Task<IReadOnlyList<Guid>> FindUserIdsByNameAsync(string term, CancellationToken ct = default);
}
