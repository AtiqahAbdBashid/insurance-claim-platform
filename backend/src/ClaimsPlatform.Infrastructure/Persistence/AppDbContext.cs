using ClaimsPlatform.Modules.Claims.Domain;
using ClaimsPlatform.Modules.Claims.Persistence;
using ClaimsPlatform.Modules.Identity.Domain;
using ClaimsPlatform.Modules.Identity.Persistence;
using ClaimsPlatform.SharedKernel.Markets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ClaimsPlatform.Infrastructure.Persistence;

/// <summary>
/// Single shared context (D12). Each module owns its entity configurations; this class only wires them together and
/// declares the cross-module foreign keys (Users/Markets) that no single module can see.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Market> Markets => Set<Market>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserMarketAccess> UserMarketAccess => Set<UserMarketAccess>();
    public DbSet<Claim> Claims => Set<Claim>();
    public DbSet<ClaimActivity> ClaimActivities => Set<ClaimActivity>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.ApplyConfigurationsFromAssembly(typeof(UserConfiguration).Assembly);   // Identity module
        b.ApplyConfigurationsFromAssembly(typeof(ClaimConfiguration).Assembly);  // Claims module
        b.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);        // Markets, Outbox

        // Cross-module relationships. Restrict: reference data and users are never cascade-deleted with claims.
        b.Entity<User>().HasOne<Market>().WithMany().HasForeignKey(u => u.MarketCode).OnDelete(DeleteBehavior.Restrict);
        b.Entity<UserMarketAccess>().HasOne<Market>().WithMany().HasForeignKey(m => m.MarketCode).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Claim>().HasOne<Market>().WithMany().HasForeignKey(c => c.MarketCode).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Claim>().HasOne<User>().WithMany().HasForeignKey(c => c.ClaimantId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Claim>().HasOne<User>().WithMany().HasForeignKey(c => c.AssignedOfficerId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<ClaimActivity>().HasOne<User>().WithMany().HasForeignKey(a => a.ActorUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Used only by `dotnet ef` so migrations never need the JWT key or other runtime secrets.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(Environment.GetEnvironmentVariable("ConnectionStrings__Claims") ?? "Data Source=claims.db")
            .Options);
}
