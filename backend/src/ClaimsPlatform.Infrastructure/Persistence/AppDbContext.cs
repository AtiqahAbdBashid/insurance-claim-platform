using ClaimsPlatform.Modules.Claims.Contracts;
using ClaimsPlatform.Modules.Claims.Domain;
using ClaimsPlatform.Modules.Claims.Persistence;
using ClaimsPlatform.Modules.Identity.Domain;
using ClaimsPlatform.Modules.Identity.Persistence;
using ClaimsPlatform.SharedKernel.Markets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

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

    /// <summary>
    /// Transactional outbox (D9, §9): pending claim domain events become OutboxMessages inside the same SaveChanges,
    /// so the claim, its audit entries and its events commit or roll back together. If the save fails, the outbox rows
    /// are detached and the events stay on the aggregate, so no orphaned or duplicate events are left behind.
    /// Rows are only persisted here; publishing (logging or Kafka) is the dispatcher's job (milestone 5).
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var (claims, outbox) = StageOutbox();
        try
        {
            var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            claims.ForEach(c => c.ClearPendingEvents());
            return result;
        }
        catch
        {
            outbox.ForEach(m => Entry(m).State = EntityState.Detached);
            throw;
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var (claims, outbox) = StageOutbox();
        try
        {
            var result = base.SaveChanges(acceptAllChangesOnSuccess);
            claims.ForEach(c => c.ClearPendingEvents());
            return result;
        }
        catch
        {
            outbox.ForEach(m => Entry(m).State = EntityState.Detached);
            throw;
        }
    }

    private (List<Claim> Claims, List<OutboxMessage> Outbox) StageOutbox()
    {
        var claims = ChangeTracker.Entries<Claim>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Unchanged && e.Entity.PendingEvents.Count > 0)
            .Select(e => e.Entity).ToList();
        var outbox = claims.SelectMany(c => c.PendingEvents.Select(e => ClaimIntegrationEvents.ToOutbox(c, e)))
            .Select(e => new OutboxMessage
            {
                Id = e.EventId, EventType = e.EventType, MarketCode = e.MarketCode, AggregateId = e.AggregateId,
                OccurredAt = e.OccurredAt, Payload = e.Payload,
            }).ToList();
        OutboxMessages.AddRange(outbox);
        return (claims, outbox);
    }

    /// <summary>
    /// All timestamps are UTC (§6 notes). SQLite has no time-zone type and returns DateTime with Kind=Unspecified, which
    /// would serialise without "Z" and be read as local time by clients. Every DateTime / DateTime? is therefore marked
    /// UTC on read and normalised to UTC on write. The stored TEXT format is unchanged.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();

    private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        v => v.Kind == DateTimeKind.Utc ? v : v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : DateTime.SpecifyKind(v, DateTimeKind.Utc),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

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
