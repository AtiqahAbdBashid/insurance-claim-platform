using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Api.Tests;

internal static class ClaimsTestHelpers
{
    public static async Task<HttpClient> As(this ApiFactory factory, string user)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email = $"{user}@demo.local", password = factory.DemoPassword });
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static async Task<JsonElement> Json(this HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>();

    public static Guid Id(this JsonElement claim) => claim.GetProperty("id").GetGuid();
    public static int Version(this JsonElement claim) => claim.GetProperty("version").GetInt32();
    public static string Status(this JsonElement claim) => claim.GetProperty("status").GetString()!;

    public static Task<HttpResponseMessage> Submit(this HttpClient claimant, string amount = "1234.50", string type = "Motor") =>
        claimant.PostAsJsonAsync("/api/claims", new
        {
            claimType = type, policyNumber = "MOT-SG-TEST01", incidentDate = "2026-11-01",
            description = "Fictional integration-test claim.", claimedAmount = amount,
        });

    public static Task<HttpResponseMessage> Act(this HttpClient client, Guid id, string action, object body) =>
        client.PostAsJsonAsync($"/api/claims/{id}/{action}", body);

    public static async Task<Guid> UserId(this ApiFactory factory, string user)
    {
        await using var db = factory.NewDbContext();
        return await db.Users.Where(u => u.Email == $"{user}@demo.local").Select(u => u.Id).SingleAsync();
    }

    public static async Task<Guid> ClaimId(this ApiFactory factory, string reference)
    {
        await using var db = factory.NewDbContext();
        return await db.Claims.Where(c => c.ClaimNumber == reference).Select(c => c.Id).SingleAsync();
    }

    /// <summary>(claim version, activity count, outbox count): used to prove a failed request changed nothing.</summary>
    public static async Task<(int Version, int Activities, int Outbox)> Snapshot(this ApiFactory factory, Guid claimId)
    {
        await using var db = factory.NewDbContext();
        return (await db.Claims.Where(c => c.Id == claimId).Select(c => c.Version).SingleAsync(),
            await db.ClaimActivities.CountAsync(a => a.ClaimId == claimId),
            await db.OutboxMessages.CountAsync(o => o.AggregateId == claimId));
    }

    public static async Task<List<(string Type, string Payload)>> Outbox(this ApiFactory factory, Guid claimId)
    {
        await using var db = factory.NewDbContext();
        var rows = await db.OutboxMessages.Where(o => o.AggregateId == claimId).ToListAsync();
        return rows.OrderBy(o => o.OccurredAt).Select(o => (o.EventType, o.Payload)).ToList();
    }
}
