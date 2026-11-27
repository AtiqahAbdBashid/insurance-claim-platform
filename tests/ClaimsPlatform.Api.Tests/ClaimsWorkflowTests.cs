using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ClaimsPlatform.Api.Tests;

/// <summary>Milestone 2 workflows over real HTTP + SQLite. Each test creates its own claims, or only reads seed data.</summary>
public sealed class ClaimsWorkflowTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly string[] InternalActions = ["Assigned", "Reassigned", "InternalNote"];

    private async Task<JsonElement> NewClaim(string claimant = "claimant.sg", string amount = "1234.50")
    {
        var response = await (await factory.As(claimant)).Submit(amount);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Json();
    }

    private static async Task<JsonElement> Ok(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return await response.Json();
    }

    // ---------- Submission ----------

    [Fact]
    public async Task Submit_derives_identity_market_and_currency_from_the_account()
    {
        var claimant = await factory.As("claimant.sg");
        var response = await claimant.PostAsJsonAsync("/api/claims", new
        {
            claimType = "Property", policyNumber = "PRP-SG-1", incidentDate = "2026-11-01", description = "Leak.",
            claimedAmount = "1500.5", marketCode = "MY", currencyCode = "USD", claimantId = Guid.NewGuid(), // ignored
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var claim = await response.Json();

        Assert.Equal($"/api/claims/{claim.Id()}", response.Headers.Location?.ToString());
        Assert.Matches("^SG-2026-[0-9A-HJKMNP-TV-Z]{8}$", claim.GetProperty("claimNumber").GetString());
        Assert.Equal("SG", claim.GetProperty("market").GetProperty("code").GetString());
        Assert.Equal("SGD", claim.GetProperty("currencyCode").GetString());
        Assert.Equal("1500.50", claim.GetProperty("claimedAmount").GetString()); // decimal string, currency precision
        Assert.Equal(("Submitted", 1), (claim.Status(), claim.Version()));
        Assert.False(claim.TryGetProperty("assignedOfficer", out _));
        Assert.False(claim.TryGetProperty("claimant", out _));

        await using var db = factory.NewDbContext();
        var stored = db.Claims.Single(c => c.Id == claim.Id());
        Assert.Equal(await factory.UserId("claimant.sg"), stored.ClaimantId);
        Assert.Equal(["ClaimSubmitted"], (await factory.Outbox(claim.Id())).Select(o => o.Type));
    }

    [Theory]
    [InlineData("{\"claimType\":\"Motor\",\"policyNumber\":\"P\",\"incidentDate\":\"2026-11-01\",\"description\":\"d\",\"claimedAmount\":12.5}", null)] // JSON number
    [InlineData("{\"claimType\":\"Motor\",\"policyNumber\":\"P\",\"incidentDate\":\"2026-11-01\",\"description\":\"d\",\"claimedAmount\":\"12.345\"}", "claimedAmount")]
    [InlineData("{\"claimType\":\"Motor\",\"policyNumber\":\"P\",\"incidentDate\":\"2026-11-01\",\"description\":\"d\",\"claimedAmount\":\"0\"}", "claimedAmount")]
    [InlineData("{\"policyNumber\":\"P\",\"incidentDate\":\"2026-11-01\",\"description\":\"d\",\"claimedAmount\":\"10\"}", "claimType")]
    [InlineData("{\"claimType\":\"Boat\",\"policyNumber\":\"P\",\"incidentDate\":\"2026-11-01\",\"description\":\"d\",\"claimedAmount\":\"10\"}", null)]
    [InlineData("{\"claimType\":\"Motor\",\"policyNumber\":\"P\",\"incidentDate\":\"2099-01-01\",\"description\":\"d\",\"claimedAmount\":\"10\"}", null)] // future
    [InlineData("{\"claimType\":\"Motor\",\"incidentDate\":\"2026-11-01\",\"claimedAmount\":\"10\"}", "description")]
    public async Task Invalid_submissions_are_rejected_with_400_and_persist_nothing(string json, string? field)
    {
        await using var before = factory.NewDbContext();
        var count = before.Claims.Count();

        var response = await (await factory.As("claimant.sg")).PostAsync("/api/claims", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        if (field is not null) Assert.True((await response.Json()).GetProperty("errors").TryGetProperty(field, out _));

        await using var after = factory.NewDbContext();
        Assert.Equal(count, after.Claims.Count());
    }

    // ---------- Complete lifecycles ----------

    [Fact]
    public async Task Full_lifecycle_from_submission_to_settlement()
    {
        var claimant = await factory.As("claimant.sg");
        var officer = await factory.As("officer.sg");
        var officerId = await factory.UserId("officer.sg");
        var claim = await NewClaim(amount: "2500.00");
        var id = claim.Id();

        claim = await Ok(await officer.Act(id, "assign", new { officerId, version = claim.Version() }));          // self pick-up
        Assert.Equal(("UnderReview", 2), (claim.Status(), claim.Version()));
        claim = await Ok(await officer.Act(id, "request-information", new { message = "Please send the workshop quote.", version = claim.Version() }));
        Assert.Equal("PendingInformation", claim.Status());
        claim = await Ok(await claimant.Act(id, "respond", new { message = "Quote: SGD 2,400.00 from a fictional garage.", version = claim.Version() }));
        Assert.Equal("UnderReview", claim.Status());
        claim = await Ok(await officer.Act(id, "approve", new
        {
            approvedAmount = "2400.00", decisionExplanation = "Approved for the quoted repair cost.",
            internalNotes = "CONFIDENTIAL: quote verified with garage by phone.", version = claim.Version(),
        }));
        Assert.Equal(("Approved", "2400.00", "Approved for the quoted repair cost."),
            (claim.Status(), claim.GetProperty("approvedAmount").GetString(), claim.GetProperty("decisionExplanation").GetString()));
        claim = await Ok(await officer.Act(id, "settle", new { version = claim.Version() }));
        Assert.Equal(("Settled", 6), (claim.Status(), claim.Version())); // submit=1, then +1 per action
        Assert.True(claim.GetProperty("settledAt").ValueKind == JsonValueKind.String);

        // Audit: every action recorded, in order, with internal entries visible to staff only.
        var staffTrail = await Ok(await officer.GetAsync($"/api/claims/{id}/activities"));
        var actions = staffTrail.EnumerateArray().Select(a => a.GetProperty("action").GetString()!).ToArray();
        Assert.Equal(["Approved", "Assigned", "InformationProvided", "InformationRequested", "InternalNote", "Settled", "Submitted"], actions.Order().ToArray());
        Assert.Equal(("Submitted", "Settled"), (actions[0], actions[^1])); // chronological; Approved + InternalNote share one save
        var claimantTrail = await Ok(await claimant.GetAsync($"/api/claims/{id}/activities"));
        Assert.DoesNotContain(claimantTrail.EnumerateArray(), a => InternalActions.Contains(a.GetProperty("action").GetString()));
        Assert.DoesNotContain("CONFIDENTIAL", claimantTrail.GetRawText());

        // Outbox: one row per contracted event, all committed with their actions; decimal strings; no internal notes.
        var outbox = await factory.Outbox(id);
        Assert.Equal(
            ["ClaimAssigned", "ClaimDecisionMade", "ClaimStatusChanged", "ClaimStatusChanged", "ClaimStatusChanged", "ClaimStatusChanged", "ClaimStatusChanged", "ClaimSubmitted"],
            outbox.Select(o => o.Type).Order().ToArray());
        Assert.Contains(outbox, o => o.Type == "ClaimDecisionMade" && o.Payload.Contains("\"approvedAmount\":\"2400.00\""));
        Assert.All(outbox, o => Assert.DoesNotContain("CONFIDENTIAL", o.Payload));
    }

    [Fact]
    public async Task Rejection_workflow_and_no_actions_after_a_final_decision()
    {
        var manager = await factory.As("manager.sea");
        var officer2 = await factory.As("officer2.sg");
        var claimant = await factory.As("claimant.sg");
        var claim = await NewClaim();
        var id = claim.Id();

        claim = await Ok(await manager.Act(id, "assign", new { officerId = await factory.UserId("officer2.sg"), version = claim.Version() }));
        Assert.Equal("Marcus Lim", claim.GetProperty("assignedOfficer").GetProperty("fullName").GetString());
        claim = await Ok(await officer2.Act(id, "reject", new
        {
            decisionExplanation = "Wear and tear is excluded under your policy.",
            internalNotes = "CONFIDENTIAL: photos show long-term rust.", version = claim.Version(),
        }));
        Assert.Equal("Rejected", claim.Status());

        var mine = await Ok(await claimant.GetAsync($"/api/claims/{id}"));
        Assert.Equal("Wear and tear is excluded under your policy.", mine.GetProperty("decisionExplanation").GetString());
        var trail = (await Ok(await claimant.GetAsync($"/api/claims/{id}/activities"))).GetRawText();
        Assert.Contains("Wear and tear is excluded", trail);
        Assert.DoesNotContain("CONFIDENTIAL", trail);

        var before = await factory.Snapshot(id);
        Assert.Equal(HttpStatusCode.Conflict, (await claimant.Act(id, "withdraw", new { version = claim.Version() })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await officer2.Act(id, "approve", new { approvedAmount = "10.00", version = claim.Version() })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.Act(id, "settle", new { version = claim.Version() })).StatusCode);
        Assert.Equal(before, await factory.Snapshot(id));
    }

    [Fact]
    public async Task Owner_can_withdraw_before_a_decision_but_nobody_else_can()
    {
        var claim = await NewClaim();
        Assert.Equal(HttpStatusCode.NotFound, (await (await factory.As("claimant2.sg")).Act(claim.Id(), "withdraw", new { version = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("officer.sg")).Act(claim.Id(), "withdraw", new { version = 1 })).StatusCode);

        var withdrawn = await Ok(await (await factory.As("claimant.sg")).Act(claim.Id(), "withdraw", new { version = 1 }));
        Assert.Equal("Withdrawn", withdrawn.Status());
    }

    // ---------- Access control ----------

    [Fact]
    public async Task Claimants_only_see_their_own_claims()
    {
        var other = await factory.As("claimant2.sg");
        var aishasClaim = await NewClaim("claimant.sg");

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/claims/{aishasClaim.Id()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/claims/{aishasClaim.Id()}/activities")).StatusCode);

        var list = await Ok(await other.GetAsync("/api/claims?pageSize=100"));
        var danielId = await factory.UserId("claimant2.sg");
        await using var db = factory.NewDbContext();
        var expected = db.Claims.Where(c => c.ClaimantId == danielId).Select(c => c.Id).ToHashSet();
        var returned = list.GetProperty("items").EnumerateArray().Select(c => c.Id()).ToHashSet();
        Assert.Equal(expected, returned);
        Assert.Equal(HttpStatusCode.BadRequest, (await other.GetAsync("/api/claims?assignedTo=me")).StatusCode);
    }

    [Fact]
    public async Task Staff_cannot_reach_claims_outside_their_authorised_markets()
    {
        var sgClaim = await factory.ClaimId("SG-2026-7K3M9QXD");
        var officerMy = await factory.As("officer.my");
        var managerNorth = await factory.As("manager.north");

        Assert.Equal(HttpStatusCode.NotFound, (await officerMy.GetAsync($"/api/claims/{sgClaim}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await managerNorth.GetAsync($"/api/claims/{sgClaim}/activities")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await managerNorth.Act(sgClaim, "assign", new { officerId = await factory.UserId("officer.hk"), version = 2 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await officerMy.GetAsync("/api/claims?market=SG")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await officerMy.GetAsync("/api/claims?market=XX")).StatusCode);

        var myOnly = await Ok(await (await factory.As("manager.sea")).GetAsync("/api/claims?market=MY&pageSize=100"));
        Assert.All(myOnly.GetProperty("items").EnumerateArray(), c => Assert.Equal("MY", c.GetProperty("market").GetProperty("code").GetString()));
        var north = await Ok(await managerNorth.GetAsync("/api/claims?pageSize=100"));
        Assert.All(north.GetProperty("items").EnumerateArray(), c => Assert.Contains(c.GetProperty("market").GetProperty("code").GetString(), new[] { "HK", "AU" }));
    }

    [Fact]
    public async Task Role_policies_are_enforced()
    {
        var claim = await NewClaim();
        var claimant = await factory.As("claimant.sg");
        var officer = await factory.As("officer.sg");
        var manager = await factory.As("manager.sea");

        Assert.Equal(HttpStatusCode.Forbidden, (await claimant.Act(claim.Id(), "approve", new { approvedAmount = "1.00", version = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await claimant.Act(claim.Id(), "assign", new { officerId = Guid.NewGuid(), version = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await officer.Act(claim.Id(), "respond", new { message = "x", version = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.Act(claim.Id(), "approve", new { approvedAmount = "1.00", version = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await officer.Submit()).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await claimant.GetAsync("/api/users/officers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await officer.GetAsync("/api/users/officers")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/claims")).StatusCode);

        var officers = await Ok(await manager.GetAsync("/api/users/officers?market=SG"));
        Assert.Equal(["Marcus Lim", "Priya Nair"], officers.EnumerateArray().Select(o => o.GetProperty("fullName").GetString()!).ToArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/users/officers?market=HK")).StatusCode);
    }

    // ---------- Assignment ----------

    [Fact]
    public async Task Assignment_and_reassignment_rules()
    {
        var officer = await factory.As("officer.sg");
        var manager = await factory.As("manager.sea");
        var claim = await NewClaim();
        var id = claim.Id();

        Assert.Equal(HttpStatusCode.Forbidden, (await officer.Act(id, "assign", new { officerId = await factory.UserId("officer2.sg"), version = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.Act(id, "assign", new { officerId = await factory.UserId("officer.my"), version = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.Act(id, "assign", new { officerId = await factory.UserId("claimant.sg"), version = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.Act(id, "assign", new { version = 1 })).StatusCode);

        claim = await Ok(await officer.Act(id, "assign", new { officerId = await factory.UserId("officer.sg"), version = 1 }));
        // An officer cannot take over a claim already assigned (that is a reassignment, manager-only).
        var officer2 = await factory.As("officer2.sg");
        Assert.Equal(HttpStatusCode.Forbidden, (await officer2.Act(id, "assign", new { officerId = await factory.UserId("officer2.sg"), version = claim.Version() })).StatusCode);

        claim = await Ok(await manager.Act(id, "assign", new { officerId = await factory.UserId("officer2.sg"), version = claim.Version() }));
        Assert.Equal(("UnderReview", "Marcus Lim"), (claim.Status(), claim.GetProperty("assignedOfficer").GetProperty("fullName").GetString()));

        var trail = await Ok(await manager.GetAsync($"/api/claims/{id}/activities"));
        var reassigned = trail.EnumerateArray().Single(a => a.GetProperty("action").GetString() == "Reassigned");
        Assert.Equal(("Internal", "Sarah Koh"), (reassigned.GetProperty("visibility").GetString(), reassigned.GetProperty("actor").GetProperty("fullName").GetString()));
        var previousOfficer = await factory.UserId("officer.sg");
        Assert.Contains(await factory.Outbox(id), o => o.Type == "ClaimAssigned" && o.Payload.Contains($"\"previousOfficerId\":\"{previousOfficer}\""));
    }

    [Fact]
    public async Task Concurrent_assignments_cannot_both_succeed()
    {
        var claim = await NewClaim();
        var managerA = await factory.As("manager.sea");
        var managerB = await factory.As("manager.sea");
        var priya = await factory.UserId("officer.sg");
        var marcus = await factory.UserId("officer2.sg");

        var results = await Task.WhenAll(
            managerA.Act(claim.Id(), "assign", new { officerId = priya, version = 1 }),
            managerB.Act(claim.Id(), "assign", new { officerId = marcus, version = 1 }));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], results.Select(r => r.StatusCode).Order().ToArray());
        await using var db = factory.NewDbContext();
        var stored = db.Claims.Single(c => c.Id == claim.Id());
        var winner = await results.Single(r => r.IsSuccessStatusCode).Json();
        Assert.Equal(winner.GetProperty("assignedOfficer").GetProperty("id").GetGuid(), stored.AssignedOfficerId);
        Assert.Equal(1, db.ClaimActivities.Count(a => a.ClaimId == claim.Id() && a.Action == Modules.Claims.Domain.ClaimActivityAction.Assigned));
        Assert.Single(await factory.Outbox(claim.Id()), o => o.Type == "ClaimAssigned");
    }

    // ---------- Concurrency, invalid transitions, failed operations ----------

    [Fact]
    public async Task Stale_version_is_rejected_and_changes_nothing()
    {
        var officer = await factory.As("officer.sg");
        var claim = await NewClaim();
        claim = await Ok(await officer.Act(claim.Id(), "assign", new { officerId = await factory.UserId("officer.sg"), version = 1 }));
        var before = await factory.Snapshot(claim.Id());

        var stale = await officer.Act(claim.Id(), "approve", new { approvedAmount = "100.00", version = 1 }); // current is 2
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Contains("version", (await stale.Json()).GetProperty("detail").GetString());
        Assert.Equal(before, await factory.Snapshot(claim.Id()));

        Assert.Equal(HttpStatusCode.BadRequest, (await officer.Act(claim.Id(), "approve", new { approvedAmount = "100.00" })).StatusCode); // version missing
    }

    [Fact]
    public async Task Invalid_transitions_and_rule_violations_leave_the_database_unchanged()
    {
        var officer = await factory.As("officer.sg");
        var claimant = await factory.As("claimant.sg");
        var claim = await NewClaim(amount: "500.00");
        var id = claim.Id();
        var before = await factory.Snapshot(id);

        Assert.Equal(HttpStatusCode.Conflict, (await claimant.Act(id, "respond", new { message = "Unprompted info", version = 1 })).StatusCode); // D18
        Assert.Equal(HttpStatusCode.Conflict, (await officer.Act(id, "settle", new { version = 1 })).StatusCode);
        Assert.Equal(before, await factory.Snapshot(id));

        claim = await Ok(await officer.Act(id, "assign", new { officerId = await factory.UserId("officer.sg"), version = 1 }));
        before = await factory.Snapshot(id);
        Assert.Equal(HttpStatusCode.BadRequest, (await officer.Act(id, "approve", new { approvedAmount = "500.01", version = 2 })).StatusCode);  // > claimed
        Assert.Equal(HttpStatusCode.BadRequest, (await officer.Act(id, "approve", new { approvedAmount = "1.005", version = 2 })).StatusCode);   // scale
        Assert.Equal(HttpStatusCode.BadRequest, (await officer.Act(id, "reject", new { decisionExplanation = " ", version = 2 })).StatusCode);   // required
        Assert.Equal(HttpStatusCode.BadRequest, (await officer.Act(id, "request-information", new { message = "", version = 2 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("officer2.sg")).Act(id, "approve", new { approvedAmount = "1.00", version = 2 })).StatusCode); // not assignee
        Assert.Equal(before, await factory.Snapshot(id));
    }

    // ---------- Visibility ----------

    [Fact]
    public async Task Claimant_activity_view_is_filtered_and_redacted_on_the_server()
    {
        var id = await factory.ClaimId("SG-2026-M5V8K2JD"); // seeded: assigned, internal note, approved (owner claimant2.sg)
        var claimantView = await Ok(await (await factory.As("claimant2.sg")).GetAsync($"/api/claims/{id}/activities"));
        var staffView = await Ok(await (await factory.As("officer.sg")).GetAsync($"/api/claims/{id}/activities"));

        Assert.Equal(["Submitted", "Approved"], claimantView.EnumerateArray().Select(a => a.GetProperty("action").GetString()!).ToArray());
        foreach (var a in claimantView.EnumerateArray())
        {
            Assert.False(a.TryGetProperty("visibility", out _));
            Assert.False(a.GetProperty("actor").TryGetProperty("userId", out _));
            Assert.False(a.GetProperty("actor").TryGetProperty("fullName", out _));
        }
        Assert.Equal(["You", "Claims team"], claimantView.EnumerateArray().Select(a => a.GetProperty("actor").GetProperty("displayName").GetString()!).ToArray());
        Assert.DoesNotContain("Priya", claimantView.GetRawText());
        Assert.DoesNotContain("Loss adjuster", claimantView.GetRawText());

        Assert.Contains(staffView.EnumerateArray(), a => a.GetProperty("action").GetString() == "InternalNote" && a.GetProperty("visibility").GetString() == "Internal");
        Assert.Contains(staffView.EnumerateArray(), a => a.GetProperty("actor").GetProperty("fullName").GetString() == "Priya Nair");

        var claimantClaim = await Ok(await (await factory.As("claimant2.sg")).GetAsync($"/api/claims/{id}"));
        Assert.False(claimantClaim.TryGetProperty("assignedOfficer", out _));
        var staffClaim = await Ok(await (await factory.As("officer.sg")).GetAsync($"/api/claims/{id}"));
        Assert.Equal(("Priya Nair", "Daniel Tan"), (staffClaim.GetProperty("assignedOfficer").GetProperty("fullName").GetString(), staffClaim.GetProperty("claimant").GetProperty("fullName").GetString()));
        Assert.Equal("58500.00", staffClaim.GetProperty("approvedAmount").GetString());
    }

    // ---------- Search and filters ----------

    [Fact]
    public async Task Search_filters_and_paging()
    {
        var officer = await factory.As("officer.sg");
        var byName = await Ok(await officer.GetAsync("/api/claims?search=daniel&pageSize=100"));
        Assert.All(byName.GetProperty("items").EnumerateArray(), c => Assert.Equal("Daniel Tan", c.GetProperty("claimant").GetProperty("fullName").GetString()));
        Assert.True(byName.GetProperty("totalCount").GetInt32() >= 4);

        var byRef = await Ok(await officer.GetAsync("/api/claims?search=7k3m9"));
        Assert.Equal("SG-2026-7K3M9QXD", Assert.Single(byRef.GetProperty("items").EnumerateArray()).GetProperty("claimNumber").GetString());

        var queue = await Ok(await officer.GetAsync("/api/claims?status=Submitted&assignedTo=unassigned&pageSize=100"));
        Assert.All(queue.GetProperty("items").EnumerateArray(), c =>
        {
            Assert.Equal("Submitted", c.Status());
            Assert.False(c.TryGetProperty("assignedOfficer", out _));
        });

        var page = await Ok(await officer.GetAsync("/api/claims?page=1&pageSize=2"));
        Assert.Equal(2, page.GetProperty("items").GetArrayLength());
        Assert.True(page.GetProperty("totalCount").GetInt32() > 2);

        Assert.Equal(HttpStatusCode.BadRequest, (await officer.GetAsync("/api/claims?status=Closed")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await officer.GetAsync("/api/claims?pageSize=101")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await officer.GetAsync("/api/claims?assignedTo=someone")).StatusCode);
    }
}
