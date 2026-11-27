using System.Net;
using ClaimsPlatform.Modules.Claims.Domain;
using ClaimsPlatform.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Api.Tests;

/// <summary>Milestone 2 final verification: scope cannot be bypassed via query options; mutations are atomic.</summary>
public sealed class ClaimsScopeAndAtomicityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly string[] StaffNames = ["Priya Nair", "Marcus Lim", "Sarah Koh", "Farah Aziz", "James Lau"];

    [Fact]
    public async Task Filters_search_and_paging_never_widen_the_callers_scope()
    {
        var daniel = await factory.As("claimant2.sg");
        var priyaId = await factory.UserId("officer.sg");

        // Claimant: another claimant's reference or name, other markets and staff filters yield nothing or are refused.
        Assert.Equal(0, (await (await daniel.GetAsync("/api/claims?search=SG-2026-7K3M9QXD")).Json()).GetProperty("totalCount").GetInt32()); // Aisha's claim
        Assert.Equal(0, (await (await daniel.GetAsync("/api/claims?search=Aisha")).Json()).GetProperty("totalCount").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await daniel.GetAsync("/api/claims?market=MY")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await daniel.GetAsync($"/api/claims?assignedTo={priyaId}")).StatusCode);

        // Staff outside SG: searching SG names/references or filtering by an SG officer returns nothing.
        foreach (var user in new[] { "officer.my", "manager.north" })
        {
            var staff = await factory.As(user);
            foreach (var q in new[] { "search=Aisha", "search=SG-2026", $"assignedTo={priyaId}", "status=Withdrawn" })
            {
                var page = await (await staff.GetAsync($"/api/claims?{q}&pageSize=100")).Json();
                Assert.All(page.GetProperty("items").EnumerateArray(), c => Assert.NotEqual("SG", c.GetProperty("market").GetProperty("code").GetString()));
            }
        }

        // Paging: totalCount reflects the scope only, and the maximum page size is enforced.
        var all = await (await daniel.GetAsync("/api/claims?pageSize=100")).Json();
        var pages = new List<Guid>();
        for (var p = 1; p <= 3; p++)
            pages.AddRange((await (await daniel.GetAsync($"/api/claims?page={p}&pageSize=2")).Json()).GetProperty("items").EnumerateArray().Select(c => c.Id()));
        Assert.Equal(all.GetProperty("items").EnumerateArray().Select(c => c.Id()).Take(pages.Count), pages);
        Assert.Equal(HttpStatusCode.OK, (await daniel.GetAsync("/api/claims?pageSize=100")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await daniel.GetAsync("/api/claims?pageSize=101")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await daniel.GetAsync("/api/claims?page=0")).StatusCode);
    }

    [Fact]
    public async Task Claimant_facing_claim_and_list_responses_expose_no_staff_identity_or_internal_notes()
    {
        var daniel = await factory.As("claimant2.sg");
        var raw = await (await daniel.GetAsync("/api/claims?pageSize=100")).Content.ReadAsStringAsync()
                  + await (await daniel.GetAsync($"/api/claims/{await factory.ClaimId("SG-2026-M5V8K2JD")}")).Content.ReadAsStringAsync()
                  + await (await daniel.GetAsync($"/api/claims/{await factory.ClaimId("SG-2026-R2F6Y8HA")}/activities")).Content.ReadAsStringAsync();

        Assert.All(StaffNames, n => Assert.DoesNotContain(n, raw));
        Assert.DoesNotContain("assignedOfficer", raw);
        Assert.DoesNotContain("\"claimant\"", raw);
        Assert.DoesNotContain("Loss adjuster", raw);                 // seeded internal note (M5V8K2JD)
        Assert.DoesNotContain("Workshop report confirms", raw);      // seeded internal note (R2F6Y8HA)
        Assert.DoesNotContain(await factory.UserId("officer.sg") + "", raw);
    }

    [Fact]
    public async Task Every_successful_command_writes_exactly_its_audit_entries_and_outbox_events()
    {
        var claimant = await factory.As("claimant.sg");
        var officer = await factory.As("officer.sg");
        var manager = await factory.As("manager.sea");
        var priya = await factory.UserId("officer.sg");
        var marcus = await factory.UserId("officer2.sg");

        async Task<(int Version, int Activities, int Outbox)> Step(Guid id, Func<int, Task<HttpResponseMessage>> act,
            (int Version, int Activities, int Outbox) before, int activities, string[] events)
        {
            var response = await act(before.Version);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            var after = await factory.Snapshot(id);
            Assert.Equal(before.Version + 1, after.Version);
            Assert.Equal(before.Activities + activities, after.Activities);
            var newEvents = (await factory.Outbox(id)).Skip(before.Outbox).Select(o => o.Type).Order().ToArray();
            Assert.Equal(events.Order().ToArray(), newEvents);
            return after;
        }

        var created = await (await claimant.Submit("700.00")).Json();
        var a = created.Id();
        var s = await factory.Snapshot(a);
        Assert.Equal((1, 1, 1), s); // Submitted activity + ClaimSubmitted only (no ClaimStatusChanged on creation)
        s = await Step(a, v => officer.Act(a, "assign", new { officerId = priya, version = v }), s, 1, ["ClaimAssigned", "ClaimStatusChanged"]);
        s = await Step(a, v => manager.Act(a, "assign", new { officerId = marcus, version = v }), s, 1, ["ClaimAssigned"]);          // reassign
        s = await Step(a, v => manager.Act(a, "assign", new { officerId = priya, version = v }), s, 1, ["ClaimAssigned"]);
        s = await Step(a, v => officer.Act(a, "request-information", new { message = "Photos please.", version = v }), s, 1, ["ClaimStatusChanged"]);
        s = await Step(a, v => claimant.Act(a, "respond", new { message = "Sent by email (fictional).", version = v }), s, 1, ["ClaimStatusChanged"]);
        s = await Step(a, v => officer.Act(a, "approve", new { approvedAmount = "650.00", internalNotes = "note", version = v }), s, 2, ["ClaimDecisionMade", "ClaimStatusChanged"]);
        _ = await Step(a, v => manager.Act(a, "settle", new { version = v }), s, 1, ["ClaimStatusChanged"]);

        var b = (await (await claimant.Submit("80.00")).Json()).Id();
        s = await factory.Snapshot(b);
        s = await Step(b, v => officer.Act(b, "assign", new { officerId = priya, version = v }), s, 1, ["ClaimAssigned", "ClaimStatusChanged"]);
        _ = await Step(b, v => officer.Act(b, "reject", new { decisionExplanation = "Not covered.", version = v }), s, 1, ["ClaimDecisionMade", "ClaimStatusChanged"]);

        var c = (await (await claimant.Submit("90.00")).Json()).Id();
        _ = await Step(c, v => claimant.Act(c, "withdraw", new { version = v }), await factory.Snapshot(c), 1, ["ClaimStatusChanged"]);
    }

    [Fact]
    public async Task A_save_that_fails_inside_the_transaction_persists_no_claim_change_audit_entry_or_outbox_row()
    {
        var created = await (await (await factory.As("claimant.sg")).Submit("55.00")).Json();
        var id = created.Id();
        var before = await factory.Snapshot(id);

        await using (var db = factory.NewDbContext())
        {
            var claim = await db.Claims.SingleAsync(x => x.Id == id);
            var manager = await factory.UserId("manager.sea");
            // A non-existent officer id passes the domain (market matches) but violates the FK at commit time.
            claim.AssignTo(Guid.NewGuid(), "Ghost officer", "SG", manager, UserRole.Manager, DateTime.UtcNow);
            Assert.NotEmpty(claim.PendingEvents);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Empty(db.ChangeTracker.Entries<ClaimsPlatform.Infrastructure.Persistence.OutboxMessage>());
        }

        Assert.Equal(before, await factory.Snapshot(id));
        await using var check = factory.NewDbContext();
        Assert.Equal(ClaimStatus.Submitted, (await check.Claims.SingleAsync(x => x.Id == id)).Status);
    }
}
