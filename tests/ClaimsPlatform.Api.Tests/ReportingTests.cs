using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Api.Tests;

/// <summary>Reports against the untouched seed data (24 claims). Expected figures were reconciled by hand from §12 seed data.</summary>
public sealed class ReportingSeedTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<JsonElement> Get(HttpClient c, string path)
    {
        var r = await c.GetAsync(path);
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
        return await r.Json();
    }

    private static JsonElement Row(JsonElement report, string market) =>
        report.GetProperty("exposure").EnumerateArray().Single(e => e.GetProperty("market").GetString() == market);

    [Theory]
    // market, currency, open claimed, approved unpaid, combined, open count, approved count
    [InlineData("SG", "SGD", "40770.75", "58500.00", "99270.75", 5, 1)]
    [InlineData("MY", "MYR", "15550.00", "80000.00", "95550.00", 2, 1)]
    [InlineData("TH", "THB", "380500.00", "0.00", "380500.00", 2, 0)]
    [InlineData("ID", "IDR", "28500000.00", "132000000.00", "160500000.00", 1, 1)]
    public async Task Exposure_matches_hand_reconciled_seed_figures(string market, string currency, string open, string approved, string combined, int openCount, int approvedCount)
    {
        var report = await Get(await factory.As("manager.sea"), "/api/reports/exposure");
        var row = Row(report, market);
        Assert.Equal(currency, row.GetProperty("currencyCode").GetString());
        Assert.Equal(open, row.GetProperty("openClaimedExposure").GetString());
        Assert.Equal(approved, row.GetProperty("approvedUnpaidLiability").GetString());
        Assert.Equal(combined, row.GetProperty("combinedIndicativeOutstandingExposure").GetString());
        Assert.Equal((openCount, approvedCount), (row.GetProperty("openClaimCount").GetInt32(), row.GetProperty("approvedUnpaidClaimCount").GetInt32()));
        Assert.Contains("Not an actuarial reserve", report.GetProperty("disclaimer").GetString());
        Assert.Equal(["SG", "ID", "MY", "TH"], report.GetProperty("markets").EnumerateArray().Select(m => m.GetString()!).ToArray());
    }

    [Fact]
    public async Task Exposure_reconciles_with_an_independent_query_and_excludes_terminal_claims()
    {
        var report = await Get(await factory.As("manager.sea"), "/api/reports/exposure?market=SG");
        await using var db = factory.NewDbContext();
        var sg = await db.Claims.Where(c => c.MarketCode == "SG").ToListAsync(); // independent, in-memory decimal arithmetic
        var open = sg.Where(c => c.Status is Modules.Claims.Domain.ClaimStatus.Submitted or Modules.Claims.Domain.ClaimStatus.UnderReview or Modules.Claims.Domain.ClaimStatus.PendingInformation).Sum(c => c.ClaimedAmount);
        var approved = sg.Where(c => c.Status == Modules.Claims.Domain.ClaimStatus.Approved).Sum(c => c.ApprovedAmount!.Value);
        var row = Row(report, "SG");
        Assert.Equal(open.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), row.GetProperty("openClaimedExposure").GetString());
        Assert.Equal(approved.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), row.GetProperty("approvedUnpaidLiability").GetString());

        // Approved unpaid uses the APPROVED amount (58500.00), not the claimed 62000.00; settled/rejected/withdrawn amounts never appear.
        Assert.Equal("58500.00", row.GetProperty("approvedUnpaidLiability").GetString());
        var terminal = sg.Where(c => c.Status is Modules.Claims.Domain.ClaimStatus.Settled or Modules.Claims.Domain.ClaimStatus.Rejected or Modules.Claims.Domain.ClaimStatus.Withdrawn).Sum(c => c.ClaimedAmount);
        Assert.True(terminal > 0);
        Assert.Equal((open + approved).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), row.GetProperty("combinedIndicativeOutstandingExposure").GetString());
    }

    [Fact]
    public async Task Dashboard_counts_are_consistent_and_scoped()
    {
        var sg = await Get(await factory.As("manager.sea"), "/api/reports/dashboard?market=SG");
        var dist = sg.GetProperty("statusDistribution");
        int S(string s) => dist.GetProperty(s).GetInt32();
        Assert.Equal(9, sg.GetProperty("totalClaims").GetInt32());
        Assert.Equal((2, 2, 1, 1, 1, 1, 1), (S("Submitted"), S("UnderReview"), S("PendingInformation"), S("Approved"), S("Settled"), S("Rejected"), S("Withdrawn")));
        Assert.Equal(S("Submitted") + S("UnderReview") + S("PendingInformation") + S("Approved"), sg.GetProperty("outstandingClaims").GetInt32());
        Assert.Equal(sg.GetProperty("totalClaims").GetInt32(), dist.EnumerateObject().Sum(p => p.Value.GetInt32()));
        Assert.Equal(2, sg.GetProperty("unassignedClaims").GetInt32());

        var north = await Get(await factory.As("manager.north"), "/api/reports/dashboard");
        Assert.Equal(["HK", "AU"], north.GetProperty("markets").EnumerateArray().Select(m => m.GetString()!).ToArray());
        Assert.Equal(6, north.GetProperty("totalClaims").GetInt32());
        Assert.Equal(["HK", "AU"], north.GetProperty("exposure").EnumerateArray().Select(e => e.GetProperty("market").GetString()!).ToArray());
        Assert.Equal("154600.00", Row(north, "HK").GetProperty("openClaimedExposure").GetString());
        Assert.Equal("22650.00", Row(north, "AU").GetProperty("combinedIndicativeOutstandingExposure").GetString());
        Assert.True(DateTime.UtcNow - north.GetProperty("generatedAt").GetDateTime().ToUniversalTime() < TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task Workload_attributes_active_claims_to_current_assignees_and_lists_unassigned_separately()
    {
        var report = await Get(await factory.As("manager.sea"), "/api/reports/workload?market=SG");
        var officers = report.GetProperty("officers").EnumerateArray().ToDictionary(o => o.GetProperty("officer").GetProperty("fullName").GetString()!);
        Assert.Equal(["Marcus Lim", "Priya Nair"], officers.Keys.Order().ToArray());

        var priya = officers["Priya Nair"]; // 7K3M (UR), 4HQ2 (PI), M5V8 (Approved); settled B7N4 excluded
        Assert.Equal((1, 1, 1, 3), (priya.GetProperty("underReview").GetInt32(), priya.GetProperty("pendingInformation").GetInt32(),
            priya.GetProperty("approvedAwaitingSettlement").GetInt32(), priya.GetProperty("activeTotal").GetInt32()));
        var marcus = officers["Marcus Lim"]; // Z8D1 (UR, reassigned from Priya), rejected R2F6 excluded
        Assert.Equal((1, 0, 0, 1), (marcus.GetProperty("underReview").GetInt32(), marcus.GetProperty("pendingInformation").GetInt32(),
            marcus.GetProperty("approvedAwaitingSettlement").GetInt32(), marcus.GetProperty("activeTotal").GetInt32()));
        Assert.Equal("2026-10-10T03:22:00Z", priya.GetProperty("oldestActiveSubmittedAt").GetString()); // UTC, serialised with Z

        var unassigned = Assert.Single(report.GetProperty("unassigned").EnumerateArray());
        Assert.Equal(("SG", 2), (unassigned.GetProperty("market").GetString(), unassigned.GetProperty("count").GetInt32()));
        Assert.DoesNotContain("claimant", report.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Reporting_access_is_role_and_market_scoped()
    {
        foreach (var path in new[] { "/api/reports/dashboard", "/api/reports/exposure", "/api/reports/workload", "/api/reports/performance" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("claimant.sg")).GetAsync(path)).StatusCode);
            var north = await factory.As("manager.north");
            var forbidden = await north.GetAsync(path + "?market=SG");
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            Assert.Equal("application/problem+json", forbidden.Content.Headers.ContentType?.MediaType);
            Assert.Equal(HttpStatusCode.BadRequest, (await north.GetAsync(path + "?market=XX")).StatusCode);
        }
    }

    [Fact]
    public async Task Officers_get_home_market_workload_and_performance_but_no_financial_reports()
    {
        var officer = await factory.As("officer.sg");
        foreach (var path in new[] { "/api/reports/dashboard", "/api/reports/exposure", "/api/reports/dashboard?market=SG", "/api/reports/exposure?market=SG" })
            Assert.Equal(HttpStatusCode.Forbidden, (await officer.GetAsync(path)).StatusCode);

        foreach (var path in new[] { "/api/reports/workload", "/api/reports/performance" })
        {
            var report = await Get(officer, path);
            Assert.Equal(["SG"], report.GetProperty("markets").EnumerateArray().Select(m => m.GetString()!).ToArray());
            Assert.All(report.GetProperty("officers").EnumerateArray(), o => Assert.Equal("SG", o.GetProperty("marketCode").GetString()));
            Assert.Equal(HttpStatusCode.OK, (await officer.GetAsync(path + "?market=SG")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await officer.GetAsync(path + "?market=MY")).StatusCode); // other market: 403
            Assert.Equal(HttpStatusCode.BadRequest, (await officer.GetAsync(path + "?market=XX")).StatusCode);
            var raw = report.GetRawText();
            foreach (var leaked in new[] { "Farah", "Kelvin", "Olivia", "Nattapong", "Rizky", "\"MY\"", "\"HK\"", "@demo.local" }) Assert.DoesNotContain(leaked, raw);
            Assert.DoesNotContain("Exposure", raw, StringComparison.OrdinalIgnoreCase); // no financial figures in staff reports
        }

        var officerMy = await Get(await factory.As("officer.my"), "/api/reports/workload");
        Assert.Equal(["MY"], officerMy.GetProperty("markets").EnumerateArray().Select(m => m.GetString()!).ToArray());
        Assert.Equal("Farah Aziz", Assert.Single(officerMy.GetProperty("officers").EnumerateArray()).GetProperty("officer").GetProperty("fullName").GetString());
    }

    [Fact]
    public async Task Aggregates_never_leak_other_markets_or_internal_data()
    {
        var north = await factory.As("manager.north");
        var raw = string.Concat(await Task.WhenAll(new[] { "dashboard", "exposure", "workload" }.Select(p => north.GetStringAsync($"/api/reports/{p}"))));
        foreach (var leaked in new[] { "\"SG\"", "\"MY\"", "\"TH\"", "\"ID\"", "SGD", "40770.75", "Priya Nair", "Marcus Lim", "Loss adjuster", "@demo.local" })
            Assert.DoesNotContain(leaked, raw);
        Assert.Equal(6, (await (await north.GetAsync("/api/reports/dashboard")).Json()).GetProperty("totalClaims").GetInt32()); // HK 3 + AU 3, not 24
    }
}

/// <summary>Regression: SQLite returns Unspecified DateTimes; every API timestamp must serialise as UTC with "Z" (§8.2).</summary>
public sealed class UtcTimestampTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task All_api_timestamps_are_serialised_as_utc_with_z()
    {
        var manager = await factory.As("manager.sea");
        var id = await factory.ClaimId("SG-2026-M5V8K2JD");
        var claim = await (await manager.GetAsync($"/api/claims/{id}")).Json();
        var activities = await (await manager.GetAsync($"/api/claims/{id}/activities")).Json();
        var workload = await (await manager.GetAsync("/api/reports/workload?market=SG")).Json();

        var stamps = new[] { claim.GetProperty("submittedAt"), claim.GetProperty("updatedAt"), claim.GetProperty("decidedAt"),
                             workload.GetProperty("generatedAt"), workload.GetProperty("officers")[0].GetProperty("oldestActiveSubmittedAt") }
            .Concat(activities.EnumerateArray().Select(a => a.GetProperty("occurredAt")))
            .Select(e => e.GetString()!).ToList();
        Assert.All(stamps, s => Assert.EndsWith("Z", s));
        Assert.Equal("2026-10-10T03:22:00Z", claim.GetProperty("submittedAt").GetString()); // seeded instant, unshifted
    }
}

/// <summary>Reports follow lifecycle changes immediately. Uses its own database because it mutates data.</summary>
public sealed class ReportingConsistencyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private record Snapshot(string Open, string Approved, string Combined, int Total, int Unassigned, int Outstanding, int PriyaUr, int PriyaApproved, int MarcusUr, int MarcusApproved);

    private async Task<Snapshot> Sg(HttpClient manager)
    {
        var dash = await (await manager.GetAsync("/api/reports/dashboard?market=SG")).Json();
        var row = dash.GetProperty("exposure")[0];
        var work = await (await manager.GetAsync("/api/reports/workload?market=SG")).Json();
        JsonElement O(string name) => work.GetProperty("officers").EnumerateArray().Single(o => o.GetProperty("officer").GetProperty("fullName").GetString() == name);
        return new Snapshot(row.GetProperty("openClaimedExposure").GetString()!, row.GetProperty("approvedUnpaidLiability").GetString()!,
            row.GetProperty("combinedIndicativeOutstandingExposure").GetString()!, dash.GetProperty("totalClaims").GetInt32(),
            dash.GetProperty("unassignedClaims").GetInt32(), dash.GetProperty("outstandingClaims").GetInt32(),
            O("Priya Nair").GetProperty("underReview").GetInt32(), O("Priya Nair").GetProperty("approvedAwaitingSettlement").GetInt32(),
            O("Marcus Lim").GetProperty("underReview").GetInt32(), O("Marcus Lim").GetProperty("approvedAwaitingSettlement").GetInt32());
    }

    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
        return await r.Json();
    }

    [Fact]
    public async Task Reports_update_after_each_lifecycle_action()
    {
        var manager = await factory.As("manager.sea");
        var claimant = await factory.As("claimant2.sg");
        var marcus = await factory.As("officer2.sg");
        var priyaId = await factory.UserId("officer.sg");
        var marcusId = await factory.UserId("officer2.sg");

        var s0 = await Sg(manager);
        Assert.Equal(new Snapshot("40770.75", "58500.00", "99270.75", 9, 2, 6, 1, 1, 1, 0), s0);

        var claim = await Ok(await claimant.Submit("500.00"));                                                              // submission
        Assert.Equal(s0 with { Open = "41270.75", Combined = "99770.75", Total = 10, Unassigned = 3, Outstanding = 7 }, await Sg(manager));

        claim = await Ok(await manager.Act(claim.Id(), "assign", new { officerId = priyaId, version = claim.Version() })); // assignment
        Assert.Equal(s0 with { Open = "41270.75", Combined = "99770.75", Total = 10, Outstanding = 7, PriyaUr = 2 }, await Sg(manager));

        claim = await Ok(await manager.Act(claim.Id(), "assign", new { officerId = marcusId, version = claim.Version() })); // reassignment
        Assert.Equal(s0 with { Open = "41270.75", Combined = "99770.75", Total = 10, Outstanding = 7, MarcusUr = 2 }, await Sg(manager));

        claim = await Ok(await marcus.Act(claim.Id(), "approve", new { approvedAmount = "450.00", version = claim.Version() })); // approval: claimed out, approved in
        Assert.Equal(s0 with { Approved = "58950.00", Combined = "99720.75", Total = 10, Outstanding = 7, MarcusApproved = 1 }, await Sg(manager));

        _ = await Ok(await marcus.Act(claim.Id(), "settle", new { version = claim.Version() }));                            // settlement: leaves exposure
        Assert.Equal(s0 with { Total = 10 }, await Sg(manager));

        var rejected = await Ok(await claimant.Submit("300.00"));
        rejected = await Ok(await manager.Act(rejected.Id(), "assign", new { officerId = marcusId, version = rejected.Version() }));
        _ = await Ok(await marcus.Act(rejected.Id(), "reject", new { decisionExplanation = "Not covered.", version = rejected.Version() })); // rejection
        Assert.Equal(s0 with { Total = 11 }, await Sg(manager));

        var withdrawn = await Ok(await claimant.Submit("200.00"));
        _ = await Ok(await claimant.Act(withdrawn.Id(), "withdraw", new { version = withdrawn.Version() }));               // withdrawal
        Assert.Equal(s0 with { Total = 12 }, await Sg(manager));
    }

    [Fact]
    public async Task Decimal_aggregation_is_exact_and_markets_without_qualifying_claims_report_zero()
    {
        var manager = await factory.As("manager.north");
        var claimantAu = await factory.As("claimant.au");
        var before = await (await manager.GetAsync("/api/reports/exposure?market=AU")).Json();
        Assert.Equal("8450.00", before.GetProperty("exposure")[0].GetProperty("openClaimedExposure").GetString());

        _ = await Ok(await claimantAu.Submit("0.10"));
        _ = await Ok(await claimantAu.Submit("0.20"));
        var after = await (await manager.GetAsync("/api/reports/exposure?market=AU")).Json();
        Assert.Equal("8450.30", after.GetProperty("exposure")[0].GetProperty("openClaimedExposure").GetString()); // 0.1 + 0.2 = 0.3 exactly

        // Withdraw every open HK claim: HK must still be reported, with zeros in its own currency.
        var claimantHk = await factory.As("claimant.hk");
        var hkClaims = (await (await claimantHk.GetAsync("/api/claims?pageSize=100")).Json()).GetProperty("items").EnumerateArray()
            .Where(c => c.Status() is "Submitted" or "UnderReview" or "PendingInformation").ToList();
        foreach (var c in hkClaims) _ = await Ok(await claimantHk.Act(c.Id(), "withdraw", new { version = c.Version() }));

        var hk = (await (await manager.GetAsync("/api/reports/exposure")).Json()).GetProperty("exposure").EnumerateArray().Single(e => e.GetProperty("market").GetString() == "HK");
        Assert.Equal(("HKD", "0.00", "0.00", "0.00", 0, 0),
            (hk.GetProperty("currencyCode").GetString(), hk.GetProperty("openClaimedExposure").GetString(), hk.GetProperty("approvedUnpaidLiability").GetString(),
             hk.GetProperty("combinedIndicativeOutstandingExposure").GetString(), hk.GetProperty("openClaimCount").GetInt32(), hk.GetProperty("approvedUnpaidClaimCount").GetInt32()));

        var work = await (await manager.GetAsync("/api/reports/workload?market=HK")).Json();
        var kelvin = Assert.Single(work.GetProperty("officers").EnumerateArray());   // officer with zero active claims is still listed
        Assert.Equal((0, (string?)null), (kelvin.GetProperty("activeTotal").GetInt32(), kelvin.GetProperty("oldestActiveSubmittedAt").ValueKind == JsonValueKind.Null ? null : "set"));
        Assert.Equal(0, work.GetProperty("unassigned")[0].GetProperty("count").GetInt32());
    }
}
