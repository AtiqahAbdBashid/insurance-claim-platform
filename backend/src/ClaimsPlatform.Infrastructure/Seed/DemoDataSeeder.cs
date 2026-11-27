using ClaimsPlatform.Infrastructure.Persistence;
using ClaimsPlatform.Modules.Claims.Domain;
using ClaimsPlatform.Modules.Identity.Domain;
using ClaimsPlatform.SharedKernel.Markets;
using ClaimsPlatform.SharedKernel.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClaimsPlatform.Infrastructure.Seed;

public sealed class SeedOptions
{
    public const int MinimumPasswordLength = 12;
    public bool Enabled { get; set; }
    /// <summary>From user-secrets / environment only (D22). Never committed; only its hash is stored.</summary>
    public string? DemoUserPassword { get; set; }
}

public sealed record SeedResult(int MarketsUpserted, int UsersCreated, int ClaimsCreated);

/// <summary>
/// Idempotent fictional demo data (ARCHITECTURE.md §12, D23). Markets are upserted from configuration every run;
/// users and claims are created only when their tables are empty. Claims reach their status by replaying real
/// domain transitions, so audit trails are consistent. Data mirrors the approved frontend mock (same people and
/// references) plus four extra claims so every market has at least three.
/// </summary>
public sealed class DemoDataSeeder(AppDbContext db, IMarketCatalog markets, IPasswordHasher<User> hasher, SeedOptions options, ILogger<DemoDataSeeder> logger)
{
    private static readonly (string Key, string Name, UserRole Role, string Market, string[] Extra)[] DemoUsers =
    [
        ("claimant.sg", "Aisha Rahman", UserRole.Claimant, "SG", []),
        ("claimant2.sg", "Daniel Tan", UserRole.Claimant, "SG", []),
        ("claimant.my", "Hafiz Ismail", UserRole.Claimant, "MY", []),
        ("claimant.hk", "Grace Wong", UserRole.Claimant, "HK", []),
        ("claimant.au", "Liam O'Connor", UserRole.Claimant, "AU", []),
        ("claimant.th", "Ploy Chaiyaporn", UserRole.Claimant, "TH", []),
        ("claimant.id", "Dewi Lestari", UserRole.Claimant, "ID", []),
        ("officer.sg", "Priya Nair", UserRole.ClaimsOfficer, "SG", []),
        ("officer2.sg", "Marcus Lim", UserRole.ClaimsOfficer, "SG", []),
        ("officer.my", "Farah Aziz", UserRole.ClaimsOfficer, "MY", []),
        ("officer.hk", "Kelvin Cheung", UserRole.ClaimsOfficer, "HK", []),
        ("officer.au", "Olivia Bennett", UserRole.ClaimsOfficer, "AU", []),
        ("officer.th", "Nattapong Srisuk", UserRole.ClaimsOfficer, "TH", []),
        ("officer.id", "Rizky Pratama", UserRole.ClaimsOfficer, "ID", []),
        ("manager.sea", "Sarah Koh", UserRole.Manager, "SG", ["MY", "TH", "ID"]),
        ("manager.north", "James Lau", UserRole.Manager, "HK", ["AU"]),
    ];

    private sealed record SeedClaim(string Ref, string Market, string Claimant, ClaimType Type, string Policy, string Incident,
        string Submitted, string Description, decimal Claimed, ClaimStatus Status, string? Officer = null, string? ReassignedFrom = null,
        decimal? Approved = null, string? Explanation = null, string? Question = null, string? Response = null, string? InternalNote = null);

    private static readonly SeedClaim[] DemoClaims =
    [
        new("SG-2026-7K3M9QXD", "SG", "claimant.sg", ClaimType.Motor, "MOT-SG-448120", "2026-11-14", "2026-11-16T02:14:00Z", "Rear-end collision at a junction on Bukit Timah Road. Rear bumper and tail lights damaged.", 4200.50m, ClaimStatus.UnderReview, "officer.sg"),
        new("SG-2026-4HQ2W8ZN", "SG", "claimant.sg", ClaimType.Property, "PRP-SG-210587", "2026-10-30", "2026-11-02T08:40:00Z", "Water leak from the unit above damaged the kitchen ceiling and built-in cabinets.", 18750.00m, ClaimStatus.PendingInformation, "officer.sg", Question: "Please provide the contractor’s itemised repair quotation and the management office incident report."),
        new("SG-2026-9TXB3R6P", "SG", "claimant2.sg", ClaimType.Motor, "MOT-SG-503377", "2026-11-22", "2026-11-24T05:05:00Z", "Side mirror and front door scratched by a passing vehicle in a car park.", 2380.00m, ClaimStatus.Submitted),
        new("SG-2026-M5V8K2JD", "SG", "claimant2.sg", ClaimType.Property, "PRP-SG-339046", "2026-10-08", "2026-10-10T03:22:00Z", "Electrical fire in the study room. Furniture, flooring and a laptop destroyed.", 62000.00m, ClaimStatus.Approved, "officer.sg", Approved: 58500.00m, Explanation: "Approved for the assessed replacement value. Depreciation applied to the laptop and furniture per policy schedule.", InternalNote: "Fire brigade report consistent with claim. Loss adjuster valuation SGD 58,500.00."),
        new("SG-2026-B7N4C9GE", "SG", "claimant.sg", ClaimType.Motor, "MOT-SG-448120", "2026-10-03", "2026-10-05T01:10:00Z", "Windscreen cracked by debris on the expressway.", 1150.00m, ClaimStatus.Settled, "officer.sg", Approved: 1150.00m, Explanation: "Windscreen replacement approved in full."),
        new("SG-2026-R2F6Y8HA", "SG", "claimant2.sg", ClaimType.Motor, "MOT-SG-503377", "2026-10-19", "2026-10-21T09:45:00Z", "Engine damage after driving through a flooded road.", 7900.00m, ClaimStatus.Rejected, "officer2.sg", Explanation: "Flood damage to the engine is excluded under section 4.2 of your motor policy.", InternalNote: "Policy excludes flood-related mechanical damage. Workshop report confirms water ingress."),
        new("SG-2026-E3W9P5KT", "SG", "claimant.sg", ClaimType.Property, "PRP-SG-210587", "2026-10-12", "2026-10-14T06:30:00Z", "Broken window from a fallen branch.", 3200.00m, ClaimStatus.Withdrawn),
        new("SG-2026-Z8D1M4QS", "SG", "claimant2.sg", ClaimType.Motor, "MOT-SG-503377", "2026-11-09", "2026-11-11T04:18:00Z", "Low-speed collision with a bollard. Front bumper and headlamp replacement.", 5640.25m, ClaimStatus.UnderReview, "officer2.sg", ReassignedFrom: "officer.sg", Question: "Please provide details of the damage and the workshop estimate.", Response: "Workshop estimate from a fictional garage: bumper SGD 3,100.00, headlamp SGD 2,540.25."),
        new("SG-2026-H6J3T7VC", "SG", "claimant.sg", ClaimType.Property, "PRP-SG-210587", "2026-11-20", "2026-11-25T07:50:00Z", "Burst pipe in the bathroom damaged the flooring.", 9800.00m, ClaimStatus.Submitted),
        new("MY-2026-5PK8N2WX", "MY", "claimant.my", ClaimType.Motor, "MOT-MY-118204", "2026-11-05", "2026-11-07T02:00:00Z", "Collision on the Federal Highway. Front-end damage.", 12400.00m, ClaimStatus.UnderReview, "officer.my"),
        new("MY-2026-Q4A7G3MR", "MY", "claimant.my", ClaimType.Property, "PRP-MY-772910", "2026-10-15", "2026-10-17T03:30:00Z", "Roof damage after a severe storm.", 86500.00m, ClaimStatus.Approved, "officer.my", Approved: 80000.00m, Explanation: "Approved up to the policy sum insured for roof structures."),
        new("MY-2026-T9C2E6YB", "MY", "claimant.my", ClaimType.Motor, "MOT-MY-118204", "2026-11-21", "2026-11-23T01:15:00Z", "Vehicle broken into; window and audio system damaged.", 3150.00m, ClaimStatus.Submitted),
        new("HK-2026-W3R8D5NF", "HK", "claimant.hk", ClaimType.Property, "PRP-HK-650318", "2026-10-28", "2026-10-31T06:00:00Z", "Typhoon damage to balcony glass and interior fittings.", 145000.00m, ClaimStatus.PendingInformation, "officer.hk", Question: "Please confirm whether the building management has lodged a separate claim for the balcony structure."),
        new("HK-2026-G7M2X9KA", "HK", "claimant.hk", ClaimType.Motor, "MOT-HK-209971", "2026-10-01", "2026-10-03T02:45:00Z", "Third-party collision in Kowloon Bay.", 22800.00m, ClaimStatus.Settled, "officer.hk", Approved: 21500.00m, Explanation: "Approved for the agreed repair cost."),
        new("HK-2026-J4P7T2WS", "HK", "claimant.hk", ClaimType.Motor, "MOT-HK-209971", "2026-11-23", "2026-11-25T03:00:00Z", "Scraped rear wheel arch while parking.", 9600.00m, ClaimStatus.Submitted),
        new("AU-2026-N6B4V1TQ", "AU", "claimant.au", ClaimType.Motor, "MOT-AU-930142", "2026-11-12", "2026-11-13T23:20:00Z", "Hail damage to bonnet and roof.", 8450.00m, ClaimStatus.UnderReview, "officer.au"),
        new("AU-2026-C8Y3H7PE", "AU", "claimant.au", ClaimType.Property, "PRP-AU-415508", "2026-10-09", "2026-10-11T00:40:00Z", "Gradual water damage to bathroom tiles.", 34200.00m, ClaimStatus.Rejected, "officer.au", Explanation: "Gradual deterioration is not covered under your home policy."),
        new("AU-2026-R5K9M3XB", "AU", "claimant.au", ClaimType.Property, "PRP-AU-415508", "2026-10-25", "2026-10-27T01:30:00Z", "Storm damage to the garage door and fence.", 15800.00m, ClaimStatus.Approved, "officer.au", Approved: 14200.00m, Explanation: "Approved for the assessed repair cost of storm damage."),
        new("TH-2026-K2Z5Q9DM", "TH", "claimant.th", ClaimType.Motor, "MOT-TH-307765", "2026-11-18", "2026-11-20T04:10:00Z", "Motorcycle collision at an intersection in Bangkok.", 68000.00m, ClaimStatus.Submitted),
        new("TH-2026-F4T8W2JH", "TH", "claimant.th", ClaimType.Property, "PRP-TH-582201", "2026-11-02", "2026-11-04T03:00:00Z", "Flooding damaged the ground floor of a shophouse.", 312500.00m, ClaimStatus.UnderReview, "officer.th"),
        new("TH-2026-V3N6B8QY", "TH", "claimant.th", ClaimType.Motor, "MOT-TH-307765", "2026-10-06", "2026-10-08T02:15:00Z", "Front-end damage after a collision during a delivery trip.", 24500.00m, ClaimStatus.Rejected, "officer.th", Explanation: "The vehicle was being used for commercial delivery, which is excluded under your private motor policy.", InternalNote: "Rider confirmed delivery work at the time of the incident."),
        new("ID-2026-X7E3R5GB", "ID", "claimant.id", ClaimType.Motor, "MOT-ID-440690", "2026-11-06", "2026-11-08T05:30:00Z", "Collision on the Jakarta outer ring road.", 28500000.00m, ClaimStatus.PendingInformation, "officer.id", Question: "Please provide the police report reference number."),
        new("ID-2026-P9H6K4NC", "ID", "claimant.id", ClaimType.Property, "PRP-ID-118835", "2026-10-11", "2026-10-13T02:20:00Z", "Fire damage to a residential property in Bandung.", 145000000.00m, ClaimStatus.Approved, "officer.id", Approved: 132000000.00m, Explanation: "Approved for the assessed rebuild cost."),
        new("ID-2026-D2W5H9KT", "ID", "claimant.id", ClaimType.Motor, "MOT-ID-440690", "2026-10-02", "2026-10-04T04:00:00Z", "Rear bumper damaged by a reversing truck.", 12750000.00m, ClaimStatus.Settled, "officer.id", Approved: 12750000.00m, Explanation: "Approved in full."),
    ];

    public async Task<SeedResult> SeedAsync(CancellationToken ct = default)
    {
        var upserted = await UpsertMarketsAsync(ct);
        var users = await SeedUsersAsync(ct);
        var claims = await SeedClaimsAsync(ct);
        logger.LogInformation("Seeding complete: {Markets} markets upserted, {Users} users created, {Claims} claims created.", upserted, users, claims);
        return new SeedResult(upserted, users, claims);
    }

    private async Task<int> UpsertMarketsAsync(CancellationToken ct)
    {
        var existing = await db.Markets.ToDictionaryAsync(m => m.Code, ct);
        foreach (var def in markets.All)
        {
            if (!existing.TryGetValue(def.Code, out var row)) db.Markets.Add(row = new Market { Code = def.Code });
            row.Name = def.Name;
            row.CurrencyCode = def.CurrencyCode;
            row.CurrencyDecimals = def.CurrencyDecimals;
            row.TimeZone = def.TimeZone;
            row.IsActive = def.IsActive;
        }
        await db.SaveChangesAsync(ct);
        return markets.All.Count;
    }

    private async Task<int> SeedUsersAsync(CancellationToken ct)
    {
        if (await db.Users.AnyAsync(ct)) return 0;
        if (string.IsNullOrEmpty(options.DemoUserPassword))
        {
            logger.LogWarning("Seed:DemoUserPassword is not configured; demo users were NOT created and every demo login will fail. See README.");
            return 0;
        }
        if (options.DemoUserPassword.Length < SeedOptions.MinimumPasswordLength)
        {
            logger.LogWarning("Seed:DemoUserPassword is shorter than the minimum {Min} characters; demo users were NOT created and every demo login will fail. See README.", SeedOptions.MinimumPasswordLength);
            return 0;
        }

        var created = DateTime.UtcNow;
        foreach (var (key, name, role, market, extra) in DemoUsers)
        {
            var user = new User($"{key}@demo.local", name, role, market, created);
            user.SetPasswordHash(hasher.HashPassword(user, options.DemoUserPassword));
            foreach (var m in extra) user.GrantMarket(m);
            db.Users.Add(user);
        }
        await db.SaveChangesAsync(ct);
        return DemoUsers.Length;
    }

    private async Task<int> SeedClaimsAsync(CancellationToken ct)
    {
        if (await db.Claims.AnyAsync(ct) || !await db.Users.AnyAsync(ct)) return 0;

        var users = await db.Users.Include(u => u.MarketAccess).ToListAsync(ct);
        var byKey = users.ToDictionary(u => u.Email.Split('@')[0]);
        foreach (var s in DemoClaims) db.Claims.Add(Replay(s, byKey, users));
        await db.SaveChangesAsync(ct);
        return DemoClaims.Length;
    }

    private Claim Replay(SeedClaim s, Dictionary<string, User> byKey, List<User> users)
    {
        var market = markets.Get(s.Market);
        var claimant = byKey[s.Claimant];
        var manager = users.First(u => u.Role == UserRole.Manager && u.AuthorisedMarkets().Contains(s.Market));
        var t = DateTime.Parse(s.Submitted, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);
        DateTime After(double hours) => t = t.AddHours(hours);

        var claim = Claim.Submit(s.Ref, claimant.Id, market, s.Type, s.Policy, DateOnly.Parse(s.Incident), s.Description, s.Claimed, t);
        if (s.Status == ClaimStatus.Withdrawn) { claim.Withdraw(claimant.Id, After(30)); claim.ClearPendingEvents(); return claim; }
        if (s.Officer is null) { claim.ClearPendingEvents(); return claim; }

        var officer = byKey[s.Officer];
        if (s.ReassignedFrom is not null)
        {
            var first = byKey[s.ReassignedFrom];
            claim.AssignTo(first.Id, first.FullName, first.MarketCode, manager.Id, UserRole.Manager, After(4));
            claim.AssignTo(officer.Id, officer.FullName, officer.MarketCode, manager.Id, UserRole.Manager, After(20));
        }
        else claim.AssignTo(officer.Id, officer.FullName, officer.MarketCode, manager.Id, UserRole.Manager, After(5));

        if (s.Question is not null) claim.RequestInformation(officer.Id, s.Question, After(26));
        if (s.Response is not null) claim.ProvideInformation(claimant.Id, s.Response, After(40));

        if (s.Status is ClaimStatus.Approved or ClaimStatus.Settled)
            claim.Approve(officer.Id, s.Approved!.Value, s.Explanation, s.InternalNote, market, After(52));
        if (s.Status == ClaimStatus.Rejected)
            claim.Reject(officer.Id, s.Explanation!, s.InternalNote, After(52));
        if (s.Status == ClaimStatus.Settled)
            claim.Settle(officer.Id, UserRole.ClaimsOfficer, After(96));

        if (claim.Status != s.Status) throw new InvalidOperationException($"Seed claim {s.Ref} ended in {claim.Status}, expected {s.Status}.");
        claim.ClearPendingEvents(); // seeded history is not published as new integration events
        return claim;
    }
}
