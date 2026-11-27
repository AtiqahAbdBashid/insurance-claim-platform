using ClaimsPlatform.Modules.Claims.Domain;
using ClaimsPlatform.SharedKernel.Errors;
using ClaimsPlatform.SharedKernel.Markets;
using ClaimsPlatform.SharedKernel.Money;
using ClaimsPlatform.SharedKernel.Security;
using ClaimsPlatform.SharedKernel.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClaimsPlatform.Modules.Reporting;

// ---------- Response contracts (ARCHITECTURE.md §8.3, D24). Amounts are decimal strings with currencyCode. ----------

public sealed record ExposureRow(string Market, string CurrencyCode,
    string OpenClaimedExposure, string ApprovedUnpaidLiability, string CombinedIndicativeOutstandingExposure,
    int OpenClaimCount, int ApprovedUnpaidClaimCount);

public sealed record DashboardResponse(DateTime GeneratedAt, IReadOnlyList<string> Markets,
    int TotalClaims, int OutstandingClaims, int UnassignedClaims,
    IReadOnlyDictionary<ClaimStatus, int> StatusDistribution, IReadOnlyList<ExposureRow> Exposure);

public sealed record ExposureResponse(DateTime GeneratedAt, IReadOnlyList<string> Markets, IReadOnlyList<ExposureRow> Exposure, string Disclaimer);

public sealed record OfficerRef(Guid Id, string FullName);

public sealed record OfficerWorkloadRow(OfficerRef Officer, string MarketCode,
    int UnderReview, int PendingInformation, int ApprovedAwaitingSettlement, int ActiveTotal,
    DateTime? OldestActiveSubmittedAt, int? OldestActiveAgeDays);

public sealed record UnassignedRow(string Market, int Count, DateTime? OldestSubmittedAt, int? OldestAgeDays);

public sealed record PersonRef(Guid Id, string FullName);

/// <summary>Historical actions performed by an officer in the window (attributed to the actor in the audit trail).</summary>
public sealed record OfficerPerformanceRow(PersonRef Officer, string MarketCode, int Approvals, int Rejections, int Settlements,
    int Decisions, double? MeanDaysToDecision, double? MedianDaysToDecision);

/// <summary>Settlements performed by managers, reported separately so they are never credited to officers.</summary>
public sealed record ManagerSettlementRow(PersonRef Manager, int Settlements);

public sealed record PerformanceResponse(DateTime GeneratedAt, IReadOnlyList<string> Markets, DateTime? From, DateTime? To,
    IReadOnlyList<OfficerPerformanceRow> Officers, IReadOnlyList<ManagerSettlementRow> ManagerSettlements, string Notes);

public sealed record WorkloadResponse(DateTime GeneratedAt, IReadOnlyList<string> Markets,
    IReadOnlyList<OfficerWorkloadRow> Officers, IReadOnlyList<UnassignedRow> Unassigned);

/// <summary>
/// Read-only reporting over the live database (no caching, so results reflect the latest committed state).
/// Grouping, counting and summing run in SQLite through EF Core LINQ. Decimal sums translate to EF's exact
/// <c>ef_sum</c>, never SQLite's floating-point SUM (§6.3.2). Every query is restricted to the caller's resolved
/// market scope (§4.5), and markets with no qualifying claims are reported as zero.
/// </summary>
public sealed class ReportingService(DbContext db, IMarketCatalog markets, IUserDirectory users, TimeProvider clock)
{
    public const string ExposureDisclaimer =
        "Indicative figures based on claimed and approved amounts. Not an actuarial reserve, provision or confirmed financial obligation. Currencies are never combined.";

    private static readonly ClaimStatus[] OpenStatuses = [ClaimStatus.Submitted, ClaimStatus.UnderReview, ClaimStatus.PendingInformation];
    private static readonly ClaimStatus[] OutstandingStatuses = [.. OpenStatuses, ClaimStatus.Approved];
    private static readonly ClaimStatus[] ActiveWorkloadStatuses = [ClaimStatus.UnderReview, ClaimStatus.PendingInformation, ClaimStatus.Approved];

    private sealed record StatusAggregate(string MarketCode, ClaimStatus Status, int Count, decimal Claimed, decimal Approved);

    public async Task<DashboardResponse> DashboardAsync(MarketAccessScope scope, string? market, CancellationToken ct)
    {
        var codes = ResolveMarkets(scope, market);
        var now = clock.GetUtcNow().UtcDateTime;
        var aggregates = await AggregateAsync(codes, ct);
        var unassigned = await Claims(codes).CountAsync(c => c.Status == ClaimStatus.Submitted && c.AssignedOfficerId == null, ct);

        var distribution = Enum.GetValues<ClaimStatus>().ToDictionary(s => s, s => aggregates.Where(a => a.Status == s).Sum(a => a.Count));
        return new DashboardResponse(now, codes,
            TotalClaims: distribution.Values.Sum(),
            OutstandingClaims: OutstandingStatuses.Sum(s => distribution[s]),
            UnassignedClaims: unassigned,
            distribution, BuildExposure(codes, aggregates));
    }

    public async Task<ExposureResponse> ExposureAsync(MarketAccessScope scope, string? market, CancellationToken ct)
    {
        var codes = ResolveMarkets(scope, market);
        return new ExposureResponse(clock.GetUtcNow().UtcDateTime, codes, BuildExposure(codes, await AggregateAsync(codes, ct)), ExposureDisclaimer);
    }

    /// <summary>
    /// Current workload snapshot, attributed to the <b>current</b> assignee (reassignment moves the claim). Active means
    /// UnderReview, PendingInformation or Approved (awaiting settlement). Terminal claims never count. Unassigned
    /// Submitted claims are reported per market, not attributed to anyone. Every active officer in scope is listed,
    /// including those with zero claims.
    /// </summary>
    public async Task<WorkloadResponse> WorkloadAsync(MarketAccessScope scope, string? market, CancellationToken ct)
    {
        var codes = ResolveMarkets(scope, market, allowOfficers: true);
        var now = clock.GetUtcNow().UtcDateTime;

        var rows = await Claims(codes)
            .Where(c => c.AssignedOfficerId != null && ActiveWorkloadStatuses.Contains(c.Status))
            .GroupBy(c => new { c.AssignedOfficerId, c.Status })
            .Select(g => new { g.Key.AssignedOfficerId, g.Key.Status, Count = g.Count(), Oldest = g.Min(c => c.SubmittedAt) })
            .ToListAsync(ct);

        var officers = await users.ListActiveOfficersAsync(codes, ct);
        var workload = officers.Select(o =>
        {
            var mine = rows.Where(r => r.AssignedOfficerId == o.Id).ToList();
            int Count(ClaimStatus s) => mine.Where(r => r.Status == s).Sum(r => r.Count);
            DateTime? oldest = mine.Count == 0 ? null : mine.Min(r => r.Oldest);
            return new OfficerWorkloadRow(new OfficerRef(o.Id, o.FullName), o.MarketCode,
                Count(ClaimStatus.UnderReview), Count(ClaimStatus.PendingInformation), Count(ClaimStatus.Approved),
                mine.Sum(r => r.Count), oldest, AgeDays(oldest, now));
        }).ToList();

        var unassignedRows = await Claims(codes)
            .Where(c => c.Status == ClaimStatus.Submitted && c.AssignedOfficerId == null)
            .GroupBy(c => c.MarketCode)
            .Select(g => new { Market = g.Key, Count = g.Count(), Oldest = g.Min(c => c.SubmittedAt) })
            .ToListAsync(ct);
        var unassigned = codes.Select(m =>
        {
            var r = unassignedRows.SingleOrDefault(x => x.Market == m);
            return new UnassignedRow(m, r?.Count ?? 0, r?.Oldest, AgeDays(r?.Oldest, now));
        }).ToList();

        return new WorkloadResponse(now, codes, workload, unassigned);
    }

    public const string PerformanceNotes =
        "Historical actions from the audit trail, attributed to the user who performed them (not the current assignee). " +
        "Window: occurredAt >= from and < to (UTC). Days to decision = decision time minus claim submission time. " +
        "Seeded demo history uses synthetic timestamps, so its durations are illustrative only. No rankings or targets.";

    private static readonly ClaimActivityAction[] PerformanceActions = [ClaimActivityAction.Approved, ClaimActivityAction.Rejected, ClaimActivityAction.Settled];

    /// <summary>
    /// Historical performance from <see cref="ClaimActivity"/> rows on claims in the caller's markets. Counts are grouped
    /// in the database by actor, role and action. Durations are computed in C# from the (database-filtered) decision rows.
    /// Every active officer in scope is listed, with zeros and null durations when they have no qualifying actions.
    /// </summary>
    public async Task<PerformanceResponse> PerformanceAsync(MarketAccessScope scope, string? market, string? from, string? to, CancellationToken ct)
    {
        var codes = ResolveMarkets(scope, market, allowOfficers: true);
        var (fromUtc, toUtc) = ParseWindow(from, to);

        var actions = db.Set<ClaimActivity>().AsNoTracking()
            .Join(Claims(codes), a => a.ClaimId, c => c.Id, (a, c) => new { a.ActorUserId, a.ActorRole, a.Action, a.OccurredAt, c.SubmittedAt })
            .Where(x => PerformanceActions.Contains(x.Action));
        if (fromUtc is { } f) actions = actions.Where(x => x.OccurredAt >= f);
        if (toUtc is { } t) actions = actions.Where(x => x.OccurredAt < t);

        var counts = await actions.GroupBy(x => new { x.ActorUserId, x.ActorRole, x.Action })
            .Select(g => new { g.Key.ActorUserId, g.Key.ActorRole, g.Key.Action, Count = g.Count() }).ToListAsync(ct);
        var decisions = await actions.Where(x => x.Action != ClaimActivityAction.Settled)
            .Select(x => new { x.ActorUserId, x.OccurredAt, x.SubmittedAt }).ToListAsync(ct);

        var officers = (await users.ListActiveOfficersAsync(codes, ct)).ToDictionary(o => o.Id);
        // Officers who acted on in-scope claims but are no longer active/in scope are still credited for their history.
        var otherActors = await users.FindManyAsync(counts.Select(c => c.ActorUserId).Where(id => !officers.ContainsKey(id)).Distinct(), ct);
        foreach (var u in otherActors.Values.Where(u => u.Role == UserRole.ClaimsOfficer)) officers[u.Id] = u;

        int Count(Guid id, ClaimActivityAction action) =>
            counts.Where(c => c.ActorUserId == id && c.ActorRole == UserRole.ClaimsOfficer && c.Action == action).Sum(c => c.Count);

        var officerRows = officers.Values.OrderBy(o => o.MarketCode).ThenBy(o => o.FullName).Select(o =>
        {
            var days = decisions.Where(d => d.ActorUserId == o.Id).Select(d => (d.OccurredAt - d.SubmittedAt).TotalDays).Order().ToList();
            var approvals = Count(o.Id, ClaimActivityAction.Approved);
            var rejections = Count(o.Id, ClaimActivityAction.Rejected);
            return new OfficerPerformanceRow(new PersonRef(o.Id, o.FullName), o.MarketCode, approvals, rejections,
                Count(o.Id, ClaimActivityAction.Settled), approvals + rejections,
                days.Count == 0 ? null : Math.Round(days.Average(), 2),
                days.Count == 0 ? null : Math.Round(Median(days), 2));
        }).ToList();

        var managerCounts = counts.Where(c => c.ActorRole == UserRole.Manager && c.Action == ClaimActivityAction.Settled).ToList();
        var managerNames = await users.FindManyAsync(managerCounts.Select(c => c.ActorUserId).Distinct(), ct);
        var managerRows = managerCounts.GroupBy(c => c.ActorUserId)
            .Select(g => new ManagerSettlementRow(new PersonRef(g.Key, managerNames.TryGetValue(g.Key, out var m) ? m.FullName : "Unknown user"), g.Sum(c => c.Count)))
            .OrderBy(r => r.Manager.FullName).ToList();

        return new PerformanceResponse(clock.GetUtcNow().UtcDateTime, codes, fromUtc, toUtc, officerRows, managerRows, PerformanceNotes);
    }

    /// <summary>ISO 8601. Values without an offset are treated as UTC. from is inclusive, to is exclusive, and from must be before to.</summary>
    private static (DateTime? From, DateTime? To) ParseWindow(string? from, string? to)
    {
        var errors = new Dictionary<string, string[]>();
        DateTime? Parse(string? value, string field)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            if (DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed))
                return parsed.UtcDateTime;
            errors[field] = ["Use an ISO 8601 date or date-time, e.g. 2026-11-01 or 2026-11-01T00:00:00Z."];
            return null;
        }
        var f = Parse(from, "from");
        var t = Parse(to, "to");
        if (f is not null && t is not null && f >= t) errors["to"] = ["Must be later than 'from' (the window is from inclusive, to exclusive)."];
        if (errors.Count > 0) throw new RequestValidationException(errors);
        return (f, t);
    }

    private static double Median(List<double> sorted) =>
        sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;

    private IQueryable<Claim> Claims(IReadOnlyList<string> codes)
    {
        var list = codes.ToList();
        return db.Set<Claim>().AsNoTracking().Where(c => list.Contains(c.MarketCode));
    }

    /// <summary>One grouped query: count and exact decimal sums per market and status, computed by the database.</summary>
    private async Task<List<StatusAggregate>> AggregateAsync(IReadOnlyList<string> codes, CancellationToken ct) =>
        (await Claims(codes)
            .GroupBy(c => new { c.MarketCode, c.Status })
            .Select(g => new { g.Key.MarketCode, g.Key.Status, Count = g.Count(), Claimed = g.Sum(c => c.ClaimedAmount), Approved = g.Sum(c => c.ApprovedAmount) })
            .ToListAsync(ct))
        .Select(r => new StatusAggregate(r.MarketCode, r.Status, r.Count, r.Claimed, r.Approved ?? 0m))
        .ToList();

    /// <summary>
    /// D24. Open claimed exposure = Σ ClaimedAmount (Submitted, UnderReview, PendingInformation). Approved unpaid liability =
    /// Σ ApprovedAmount (Approved). Combined = open + approved; the categories never overlap because each claim has one status.
    /// Settled, Rejected and Withdrawn are excluded. One row per market in scope (each market has exactly one currency).
    /// </summary>
    private List<ExposureRow> BuildExposure(IReadOnlyList<string> codes, List<StatusAggregate> aggregates) =>
        codes.Select(code =>
        {
            var def = markets.Get(code);
            var inMarket = aggregates.Where(a => a.MarketCode == code).ToList();
            var open = inMarket.Where(a => OpenStatuses.Contains(a.Status)).ToList();
            var approved = inMarket.Where(a => a.Status == ClaimStatus.Approved).ToList();
            var openSum = open.Sum(a => a.Claimed);
            var approvedSum = approved.Sum(a => a.Approved);
            string F(decimal v) => MoneyRules.Format(v, def.CurrencyDecimals);
            return new ExposureRow(code, def.CurrencyCode, F(openSum), F(approvedSum), F(openSum + approvedSum),
                open.Sum(a => a.Count), approved.Sum(a => a.Count));
        }).ToList();

    /// <summary>
    /// Managers: any authorised market. Officers (workload and performance only, D36): their scope already contains just
    /// their home market, so the standard §4.5 filter limits them to it. Claimants: never.
    /// </summary>
    private IReadOnlyList<string> ResolveMarkets(MarketAccessScope scope, string? market, bool allowOfficers = false)
    {
        var permitted = scope.Role == UserRole.Manager || (allowOfficers && scope.Role == UserRole.ClaimsOfficer);
        if (!permitted) throw new DomainForbiddenException(allowOfficers ? "This report is available to staff only." : "This report is available to managers only.");
        var filter = scope.ResolveMarketFilter(market, markets);
        return filter.Outcome switch
        {
            MarketFilterOutcome.Unsupported => throw RequestValidationException.For("market",
                $"Unsupported market. Valid codes: {string.Join(", ", markets.All.Select(m => m.Code))}."),
            MarketFilterOutcome.Forbidden => throw new DomainForbiddenException("You are not authorised for that market."),
            _ => filter.Markets,
        };
    }

    private static int? AgeDays(DateTime? since, DateTime now) => since is { } s ? (int)Math.Floor((now - s).TotalDays) : null;
}

public static class ReportingModule
{
    public static IServiceCollection AddReportingModule(this IServiceCollection services) => services.AddScoped<ReportingService>();
}
