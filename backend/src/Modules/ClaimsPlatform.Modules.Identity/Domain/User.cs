using ClaimsPlatform.SharedKernel.Security;

namespace ClaimsPlatform.Modules.Identity.Domain;

public sealed class User
{
    private readonly List<UserMarketAccess> _marketAccess = [];

    private User() { } // EF Core

    public User(string email, string fullName, UserRole role, string marketCode, DateTime createdAtUtc)
    {
        Id = Guid.NewGuid();
        Email = NormaliseEmail(email);
        FullName = fullName;
        Role = role;
        MarketCode = marketCode;
        IsActive = true;
        CreatedAt = createdAtUtc;
    }

    public Guid Id { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    /// <summary>ASP.NET Core Identity PasswordHasher (PBKDF2) output. Plain-text passwords are never stored.</summary>
    public string PasswordHash { get; private set; } = string.Empty;
    public UserRole Role { get; private set; }
    public string MarketCode { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public IReadOnlyList<UserMarketAccess> MarketAccess => _marketAccess;

    public void SetPasswordHash(string hash) => PasswordHash = hash;

    /// <summary>Extra authorised markets are a Manager-only concept (§4.3).</summary>
    public void GrantMarket(string marketCode)
    {
        if (Role != UserRole.Manager) throw new InvalidOperationException("Only managers can be granted additional markets.");
        if (marketCode != MarketCode && _marketAccess.All(m => m.MarketCode != marketCode))
            _marketAccess.Add(new UserMarketAccess(Id, marketCode));
    }

    /// <summary>Home market plus any granted markets, ordered with the home market first.</summary>
    public IReadOnlyList<string> AuthorisedMarkets() =>
        [MarketCode, .. _marketAccess.Select(m => m.MarketCode).Where(m => m != MarketCode).OrderBy(m => m, StringComparer.Ordinal)];

    public static string NormaliseEmail(string email) => email.Trim().ToLowerInvariant();
}

public sealed class UserMarketAccess
{
    private UserMarketAccess() { } // EF Core
    public UserMarketAccess(Guid userId, string marketCode) { UserId = userId; MarketCode = marketCode; }
    public Guid UserId { get; private set; }
    public string MarketCode { get; private set; } = string.Empty;
}
