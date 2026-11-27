using System.Net;
using System.Text.Json;
using ClaimsPlatform.Modules.Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Api.Tests;

/// <summary>GET /api/reports/performance: historical actions attributed to the actual actor (ClaimActivities).</summary>
public sealed class PerformanceReportTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static JsonElement Officer(JsonElement report, string name) =>
        report.GetProperty("officers").EnumerateArray().Single(o => o.GetProperty("officer").GetProperty("fullName").GetString() == name);

    private static (int A, int R, int S, int D) Counts(JsonElement o) =>
        (o.GetProperty("approvals").GetInt32(), o.GetProperty("rejections").GetInt32(), o.GetProperty("settlements").GetInt32(), o.GetProperty("decisions").GetInt32());

    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
        return await r.Json();
    }

    [Fact]
    public async Task Seed_history_is_attributed_to_actual_actors_with_accurate_durations()
    {
        var report = await Ok(await (await factory.As("manager.sea")).GetAsync("/api/reports/performance?market=SG&to=2026-11-27T00:00:00Z"));

        // Seed: Priya approved M5V8K2JD and B7N4C9GE and settled B7N4C9GE; Marcus rejected R2F6Y8HA.
        Assert.Equal((2, 0, 1, 2), Counts(Officer(report, "Priya Nair")));
        Assert.Equal((0, 1, 0, 1), Counts(Officer(report, "Marcus Lim")));
        Assert.Empty(report.GetProperty("managerSettlements").EnumerateArray());

        // Independent duration check from the audit trail (decision time minus submission time).
        await using var db = factory.NewDbContext();
        var priyaId = await factory.UserId("officer.sg");
        var days = (await db.ClaimActivities.Where(a => a.ActorUserId == priyaId && (a.Action == ClaimActivityAction.Approved || a.Action == ClaimActivityAction.Rejected))
                .Join(db.Claims, a => a.ClaimId, c => c.Id, (a, c) => new { a.OccurredAt, c.SubmittedAt }).ToListAsync())
            .Select(x => (x.OccurredAt - x.SubmittedAt).TotalDays).Order().ToList();
        Assert.Equal(2, days.Count);
        var priya = Officer(report, "Priya Nair");
        Assert.Equal(Math.Round(days.Average(), 2), priya.GetProperty("meanDaysToDecision").GetDouble());
        Assert.Equal(Math.Round((days[0] + days[1]) / 2, 2), priya.GetProperty("medianDaysToDecision").GetDouble());
        Assert.Contains("synthetic", report.GetProperty("notes").GetString());
        Assert.Equal("2026-11-27T00:00:00Z", report.GetProperty("to").GetString());
    }

    [Fact]
    public async Task Reassignment_manager_settlement_and_date_window_are_handled_correctly()
    {
        var manager = await factory.As("manager.sea");
        var claimant = await factory.As("claimant2.sg");
        var marcus = await factory.As("officer2.sg");
        var priyaId = await factory.UserId("officer.sg");
        var marcusId = await factory.UserId("officer2.sg");
        var start = DateTime.UtcNow.AddSeconds(-1).ToString("O");

        // Assigned to Priya, reassigned to Marcus, approved by Marcus, settled by the manager.
        var c = await Ok(await claimant.Submit("400.00"));
        c = await Ok(await manager.Act(c.Id(), "assign", new { officerId = priyaId, version = c.Version() }));
        c = await Ok(await manager.Act(c.Id(), "assign", new { officerId = marcusId, version = c.Version() }));
        c = await Ok(await marcus.Act(c.Id(), "approve", new { approvedAmount = "350.00", version = c.Version() }));
        _ = await Ok(await manager.Act(c.Id(), "settle", new { version = c.Version() }));
        // A second claim rejected by Marcus.
        var r = await Ok(await claimant.Submit("90.00"));
        r = await Ok(await manager.Act(r.Id(), "assign", new { officerId = marcusId, version = r.Version() }));
        _ = await Ok(await marcus.Act(r.Id(), "reject", new { decisionExplanation = "Not covered.", version = r.Version() }));

        var window = await Ok(await manager.GetAsync($"/api/reports/performance?market=SG&from={Uri.EscapeDataString(start)}"));
        Assert.Equal((1, 1, 0, 2), Counts(Officer(window, "Marcus Lim")));         // credited to the actor, not the first assignee
        var priya = Officer(window, "Priya Nair");
        Assert.Equal((0, 0, 0, 0), Counts(priya));                                // assigned first, but performed nothing
        Assert.Equal(JsonValueKind.Null, priya.GetProperty("meanDaysToDecision").ValueKind);
        Assert.Equal(JsonValueKind.Null, priya.GetProperty("medianDaysToDecision").ValueKind);
        var managerRow = Assert.Single(window.GetProperty("managerSettlements").EnumerateArray());
        Assert.Equal(("Sarah Koh", 1), (managerRow.GetProperty("manager").GetProperty("fullName").GetString(), managerRow.GetProperty("settlements").GetInt32()));
        Assert.InRange(Officer(window, "Marcus Lim").GetProperty("meanDaysToDecision").GetDouble(), 0, 0.01); // decided within seconds

        // Exclusive end: a window ending at `start` contains none of the new actions.
        var before = await Ok(await manager.GetAsync($"/api/reports/performance?market=SG&to={Uri.EscapeDataString(start)}"));
        Assert.Equal((0, 1, 0, 1), Counts(Officer(before, "Marcus Lim")));
        Assert.Empty(before.GetProperty("managerSettlements").EnumerateArray());
    }

    [Theory]
    [InlineData("from=2026-11-10&to=2026-11-10")]             // empty window
    [InlineData("from=2026-11-20T00:00:00Z&to=2026-11-01")]   // reversed
    [InlineData("from=yesterday")]
    [InlineData("to=2026-13-40")]
    public async Task Invalid_date_ranges_are_rejected(string query)
    {
        var response = await (await factory.As("manager.sea")).GetAsync($"/api/reports/performance?{query}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Officers_without_actions_are_listed_and_markets_and_roles_are_enforced()
    {
        var north = await factory.As("manager.north");
        var early = await Ok(await north.GetAsync("/api/reports/performance?to=2026-01-01")); // before any history
        Assert.Equal(["Kelvin Cheung", "Olivia Bennett"], early.GetProperty("officers").EnumerateArray().Select(o => o.GetProperty("officer").GetProperty("fullName").GetString()!).Order().ToArray());
        Assert.All(early.GetProperty("officers").EnumerateArray(), o =>
        {
            Assert.Equal((0, 0, 0, 0), Counts(o));
            Assert.Equal(JsonValueKind.Null, o.GetProperty("meanDaysToDecision").ValueKind);
        });

        var all = await Ok(await north.GetAsync("/api/reports/performance"));
        var raw = all.GetRawText();
        foreach (var leaked in new[] { "Priya", "Marcus", "Farah", "Nattapong", "Rizky", "@demo.local", "\"SG\"" }) Assert.DoesNotContain(leaked, raw);
        Assert.Equal((1, 1, 0, 2), Counts(Officer(all, "Olivia Bennett"))); // AU: approved R5K9, rejected C8Y3
        Assert.Equal((1, 0, 1, 1), Counts(Officer(all, "Kelvin Cheung")));  // HK: approved and settled G7M2

        Assert.Equal(HttpStatusCode.Forbidden, (await north.GetAsync("/api/reports/performance?market=SG")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await north.GetAsync("/api/reports/performance?market=XX")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("officer.sg")).GetAsync("/api/reports/performance?market=HK")).StatusCode); // officer: home market only
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("claimant.sg")).GetAsync("/api/reports/performance")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/reports/performance")).StatusCode);
    }
}
