using ClaimsPlatform.Modules.Identity.Domain;
using ClaimsPlatform.SharedKernel.Security;
using ClaimsPlatform.SharedKernel.Users;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Modules.Identity.Application;

/// <summary>Identity's public read model for other modules. Exposes no emails or password data.</summary>
public sealed class UserDirectory(DbContext db) : IUserDirectory
{
    private IQueryable<User> Users => db.Set<User>().AsNoTracking();

    public async Task<UserSummary?> FindAsync(Guid id, CancellationToken ct = default) =>
        await Users.Where(u => u.Id == id).Select(u => new UserSummary(u.Id, u.FullName, u.Role, u.MarketCode, u.IsActive)).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, UserSummary>> FindManyAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var list = ids.ToList();
        return list.Count == 0
            ? new Dictionary<Guid, UserSummary>()
            : await Users.Where(u => list.Contains(u.Id)).Select(u => new UserSummary(u.Id, u.FullName, u.Role, u.MarketCode, u.IsActive)).ToDictionaryAsync(u => u.Id, ct);
    }

    public async Task<IReadOnlyList<UserSummary>> ListActiveOfficersAsync(IReadOnlyCollection<string> marketCodes, CancellationToken ct = default) =>
        await Users.Where(u => u.Role == UserRole.ClaimsOfficer && u.IsActive && marketCodes.Contains(u.MarketCode))
            .OrderBy(u => u.MarketCode).ThenBy(u => u.FullName)
            .Select(u => new UserSummary(u.Id, u.FullName, u.Role, u.MarketCode, u.IsActive)).ToListAsync(ct);

    public async Task<IReadOnlyList<Guid>> FindUserIdsByNameAsync(string term, CancellationToken ct = default)
    {
        var pattern = $"%{term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
        return await Users.Where(u => EF.Functions.Like(u.FullName, pattern, "\\")).Select(u => u.Id).ToListAsync(ct);
    }
}
