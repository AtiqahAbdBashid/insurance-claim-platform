using ClaimsPlatform.Infrastructure.Persistence;
using ClaimsPlatform.Infrastructure.Seed;
using ClaimsPlatform.Modules.Claims.Domain;
using ClaimsPlatform.Modules.Claims.Persistence;
using ClaimsPlatform.Modules.Identity.Domain;
using ClaimsPlatform.SharedKernel.Markets;
using ClaimsPlatform.SharedKernel.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClaimsPlatform.Api.Tests;

public sealed class SeedDataTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly ClaimStatus[] Open = [ClaimStatus.Submitted, ClaimStatus.UnderReview, ClaimStatus.PendingInformation];

    [Fact]
    public async Task Seed_creates_the_approved_users_and_markets()
    {
        _ = factory.CreateClient(); // starts the host: migrate + seed
        await using var db = factory.NewDbContext();

        Assert.Equal(6, await db.Markets.CountAsync());
        var users = await db.Users.Include(u => u.MarketAccess).ToListAsync();
        Assert.Equal(16, users.Count);
        Assert.Equal(2, users.Count(u => u is { Role: UserRole.Claimant, MarketCode: "SG" }));
        Assert.Equal(2, users.Count(u => u is { Role: UserRole.ClaimsOfficer, MarketCode: "SG" }));
        Assert.All(new[] { "SG", "MY", "HK", "AU", "TH", "ID" }, m =>
        {
            Assert.Contains(users, u => u.Role == UserRole.Claimant && u.MarketCode == m);
            Assert.Contains(users, u => u.Role == UserRole.ClaimsOfficer && u.MarketCode == m);
        });
        Assert.Equal(["SG", "ID", "MY", "TH"], users.Single(u => u.Email == "manager.sea@demo.local").AuthorisedMarkets());
        Assert.All(users, u => Assert.EndsWith("@demo.local", u.Email));
    }

    [Fact]
    public async Task Only_salted_password_hashes_are_stored()
    {
        _ = factory.CreateClient();
        await using var db = factory.NewDbContext();
        var hasher = factory.Services.GetRequiredService<IPasswordHasher<User>>();
        var users = await db.Users.ToListAsync();

        Assert.All(users, u =>
        {
            Assert.DoesNotContain(factory.DemoPassword, u.PasswordHash);
            Assert.NotEqual(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(u, u.PasswordHash, factory.DemoPassword));
            Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(u, u.PasswordHash, factory.DemoPassword + "x"));
        });
        Assert.Equal(users.Count, users.Select(u => u.PasswordHash).Distinct().Count()); // unique salt per user
    }

    [Fact]
    public async Task Seed_claims_cover_the_lifecycle_and_every_market()
    {
        _ = factory.CreateClient();
        await using var db = factory.NewDbContext();
        var claims = await db.Claims.Include(c => c.Activities).ToListAsync();

        Assert.Equal(24, claims.Count);
        Assert.Equal(Enum.GetValues<ClaimStatus>().Order(), claims.Where(c => c.MarketCode == "SG").Select(c => c.Status).Distinct().Order());
        Assert.All(claims.GroupBy(c => c.MarketCode), g => Assert.True(g.Count() >= 3, $"{g.Key} has {g.Count()} claims"));
        Assert.True(claims.Count(c => c is { Status: ClaimStatus.Submitted, AssignedOfficerId: null }) >= 2);
        Assert.Contains(claims, c => c.Activities.Any(a => a.Action == ClaimActivityAction.Reassigned));
        Assert.Contains(claims, c => c.Activities.Any(a => a.Action == ClaimActivityAction.InternalNote));

        // Both SG claimants own claims (isolation demo), and the two SG officers have uneven workloads.
        var sg = claims.Where(c => c.MarketCode == "SG").ToList();
        Assert.Equal(2, sg.Select(c => c.ClaimantId).Distinct().Count());
        var load = sg.Where(c => c.AssignedOfficerId != null && !c.Status.IsTerminal()).GroupBy(c => c.AssignedOfficerId).Select(g => g.Count()).ToList();
        Assert.Equal(2, load.Count);
        Assert.NotEqual(load[0], load[1]);

        // References match the approved format and frontend mock.
        Assert.Contains(claims, c => c.ClaimNumber == "SG-2026-7K3M9QXD");
        Assert.All(claims, c => Assert.Matches("^[A-Z]{2}-2026-[0-9A-HJKMNP-TV-Z]{8}$", c.ClaimNumber));
    }

    [Fact]
    public async Task Seeding_is_idempotent()
    {
        _ = factory.CreateClient();
        await using var scope = factory.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync();

        Assert.Equal(new SeedResult(6, 0, 0), result);
        await using var outboxDb = factory.NewDbContext();
        Assert.Equal(0, await outboxDb.OutboxMessages.CountAsync()); // seeded history is not published as new events
        await using var db = factory.NewDbContext();
        Assert.Equal((6, 16, 24), (await db.Markets.CountAsync(), await db.Users.CountAsync(), await db.Claims.CountAsync()));
    }

    [Fact]
    public async Task Exposure_aggregates_are_exact_via_ef_core_on_sqlite()
    {
        // Regression for ARCHITECTURE.md §6.3.2: LINQ Sum must translate to EF Core's exact ef_sum, never floating point.
        _ = factory.CreateClient();
        await using var db = factory.NewDbContext();

        var sgOpen = await db.Claims.Where(c => c.MarketCode == "SG" && Open.Contains(c.Status)).SumAsync(c => c.ClaimedAmount);
        var sgApprovedUnpaid = await db.Claims.Where(c => c.MarketCode == "SG" && c.Status == ClaimStatus.Approved).SumAsync(c => c.ApprovedAmount!.Value);
        var idOpen = await db.Claims.Where(c => c.MarketCode == "ID" && Open.Contains(c.Status)).SumAsync(c => c.ClaimedAmount);

        Assert.Equal(40770.75m, sgOpen);          // matches the approved frontend mock figure
        Assert.Equal(58500.00m, sgApprovedUnpaid);
        Assert.Equal(28500000.00m, idOpen);
    }
}

/// <summary>Tests that write data get their own database so they cannot disturb the seed assertions.</summary>
public sealed class PersistenceBehaviourTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<(User Claimant, MarketDefinition Sg)> Context()
    {
        _ = factory.CreateClient();
        await using var db = factory.NewDbContext();
        return (await db.Users.SingleAsync(u => u.Email == "claimant.sg@demo.local"), factory.Services.GetRequiredService<IMarketCatalog>().Get("SG"));
    }

    [Fact]
    public async Task Tenth_plus_two_tenths_is_exactly_three_tenths_in_sqlite()
    {
        var (claimant, sg) = await Context();
        await using (var db = factory.NewDbContext())
        {
            foreach (var (r, amount) in new[] { ("SG-2026-SUM00001", 0.10m), ("SG-2026-SUM00002", 0.20m) })
                db.Claims.Add(Claim.Submit(r, claimant.Id, sg, ClaimType.Motor, "P", new DateOnly(2026, 1, 1), "Sum test", amount, DateTime.UtcNow));
            await db.SaveChangesAsync();
        }
        await using var read = factory.NewDbContext();
        Assert.Equal(0.30m, await read.Claims.Where(c => c.ClaimNumber.StartsWith("SG-2026-SUM")).SumAsync(c => c.ClaimedAmount));
    }

    [Fact]
    public async Task Concurrent_assignments_cannot_silently_overwrite_each_other()
    {
        _ = factory.CreateClient();
        await using var db1 = factory.NewDbContext();
        await using var db2 = factory.NewDbContext();
        var officers = await db1.Users.Where(u => u.Role == UserRole.ClaimsOfficer && u.MarketCode == "SG").OrderBy(u => u.Email).ToListAsync();
        var manager = await db1.Users.SingleAsync(u => u.Email == "manager.sea@demo.local");

        var first = await db1.Claims.Include(c => c.Activities).SingleAsync(c => c.ClaimNumber == "SG-2026-9TXB3R6P");
        var second = await db2.Claims.Include(c => c.Activities).SingleAsync(c => c.ClaimNumber == "SG-2026-9TXB3R6P");

        first.AssignTo(officers[0].Id, officers[0].FullName, "SG", manager.Id, UserRole.Manager, DateTime.UtcNow);
        second.AssignTo(officers[1].Id, officers[1].FullName, "SG", manager.Id, UserRole.Manager, DateTime.UtcNow);

        await db1.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db2.SaveChangesAsync());

        await using var check = factory.NewDbContext();
        var stored = await check.Claims.Include(c => c.Activities).SingleAsync(c => c.ClaimNumber == "SG-2026-9TXB3R6P");
        Assert.Equal(officers[0].Id, stored.AssignedOfficerId);
        Assert.Single(stored.Activities, a => a.Action == ClaimActivityAction.Assigned); // the losing write left no audit row
        // ...and no orphaned outbox rows: only the winner's ClaimStatusChanged + ClaimAssigned were committed.
        Assert.Equal(["ClaimAssigned", "ClaimStatusChanged"], check.OutboxMessages.Where(o => o.AggregateId == stored.Id).Select(o => o.EventType).AsEnumerable().Order().ToArray());
        Assert.Empty(db2.ChangeTracker.Entries<OutboxMessage>()); // failed save detached its staged outbox rows
    }

    [Fact]
    public async Task Reference_collision_is_retried_with_a_new_reference()
    {
        var (claimant, sg) = await Context();
        var candidates = new Queue<string>(["SG-2026-7K3M9QXD", "SG-2026-RETRY001"]); // first one already exists (seed)
        await using var db = factory.NewDbContext();

        var claim = await ClaimReferenceWriter.AddWithUniqueReferenceAsync(db, Detector, candidates.Dequeue,
            r => Claim.Submit(r, claimant.Id, sg, ClaimType.Motor, "P", new DateOnly(2026, 1, 1), "Retry test", 10m, DateTime.UtcNow),
            NullLogger.Instance);

        Assert.Equal("SG-2026-RETRY001", claim.ClaimNumber);
        Assert.Empty(candidates);
    }

    [Fact]
    public async Task Reference_retries_are_bounded()
    {
        var (claimant, sg) = await Context();
        var attempts = 0;
        await using var db = factory.NewDbContext();

        await Assert.ThrowsAsync<ClaimReferenceGenerationException>(() => ClaimReferenceWriter.AddWithUniqueReferenceAsync(db, Detector,
            () => { attempts++; return "SG-2026-7K3M9QXD"; },
            r => Claim.Submit(r, claimant.Id, sg, ClaimType.Motor, "P", new DateOnly(2026, 1, 1), "Exhaustion test", 10m, DateTime.UtcNow),
            NullLogger.Instance));

        Assert.Equal(ClaimReferenceWriter.MaxAttempts, attempts);
    }

    private IClaimNumberConflictDetector Detector => factory.Services.GetRequiredService<IClaimNumberConflictDetector>();

    [Fact]
    public async Task Unrelated_constraint_violations_are_not_retried()
    {
        var (_, sg) = await Context();
        var attempts = 0;
        await using var db = factory.NewDbContext();

        // Unknown claimant → FOREIGN KEY violation (SQLITE_CONSTRAINT_FOREIGNKEY), not a duplicate reference.
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => ClaimReferenceWriter.AddWithUniqueReferenceAsync(db, Detector,
            () => { attempts++; return $"SG-2026-FK{attempts:000000}"; },
            r => Claim.Submit(r, Guid.NewGuid(), sg, ClaimType.Motor, "P", new DateOnly(2026, 1, 1), "FK test", 10m, DateTime.UtcNow),
            NullLogger.Instance));

        Assert.Equal(1, attempts);
        var sqlite = Assert.IsType<SqliteException>(ex.InnerException);
        Assert.Equal(787, sqlite.SqliteExtendedErrorCode); // SQLITE_CONSTRAINT_FOREIGNKEY
    }

    [Fact]
    public async Task Real_duplicate_reference_is_classified_by_sqlite_error_codes()
    {
        var (claimant, sg) = await Context();
        await using var db = factory.NewDbContext();
        db.Claims.Add(Claim.Submit("SG-2026-7K3M9QXD", claimant.Id, sg, ClaimType.Motor, "P", new DateOnly(2026, 1, 1), "Dup", 10m, DateTime.UtcNow));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var sqlite = Assert.IsType<SqliteException>(ex.InnerException);
        Assert.Equal((19, 2067), (sqlite.SqliteErrorCode, sqlite.SqliteExtendedErrorCode));
        Assert.True(Detector.IsDuplicateClaimNumber(ex));
    }
}

public sealed class ClaimNumberConflictDetectorTests
{
    private static readonly SqliteClaimNumberConflictDetector Detector = new();
    private static DbUpdateException Wrap(Exception inner) => new("save failed", inner);

    [Fact]
    public void Matches_only_a_unique_violation_on_claim_number()
    {
        Assert.True(Detector.IsDuplicateClaimNumber(Wrap(new SqliteException("SQLite Error 19: 'UNIQUE constraint failed: Claims.ClaimNumber'.", 19, 2067))));
        Assert.False(Detector.IsDuplicateClaimNumber(Wrap(new SqliteException("SQLite Error 19: 'UNIQUE constraint failed: Users.Email'.", 19, 2067))));
        Assert.False(Detector.IsDuplicateClaimNumber(Wrap(new SqliteException("SQLite Error 19: 'FOREIGN KEY constraint failed'. Claims.ClaimNumber", 19, 787))));
        Assert.False(Detector.IsDuplicateClaimNumber(Wrap(new SqliteException("SQLite Error 19: 'NOT NULL constraint failed: Claims.ClaimNumber'.", 19, 1299))));
        Assert.False(Detector.IsDuplicateClaimNumber(Wrap(new InvalidOperationException("UNIQUE constraint failed: Claims.ClaimNumber"))));
    }
}
