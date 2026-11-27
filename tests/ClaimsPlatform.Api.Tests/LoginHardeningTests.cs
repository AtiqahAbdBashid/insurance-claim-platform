using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClaimsPlatform.Modules.Identity.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ClaimsPlatform.Api.Tests;

/// <summary>Counts password verifications so timing-equalisation is tested without fragile timing assertions.</summary>
internal sealed class CountingPasswordHasher : IPasswordHasher<User>
{
    private readonly PasswordHasher<User> _inner = new();
    public int Verifications;
    public string HashPassword(User user, string password) => _inner.HashPassword(user, password);
    public PasswordVerificationResult VerifyHashedPassword(User user, string hashedPassword, string providedPassword)
    {
        Interlocked.Increment(ref Verifications);
        return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
    }
}

public sealed class LoginHardeningTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static Task<HttpResponseMessage> Login(HttpClient c, string email, string password) =>
        c.PostAsJsonAsync("/api/auth/login", new { email, password });

    [Fact]
    public async Task Unknown_email_still_performs_one_password_hash_verification()
    {
        var spy = new CountingPasswordHasher();
        using var app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IPasswordHasher<User>>(spy)));
        var client = app.CreateClient();

        spy.Verifications = 0;
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(client, "nobody@demo.local", "irrelevant-password")).StatusCode);
        Assert.Equal(1, spy.Verifications);

        spy.Verifications = 0;
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(client, "claimant.sg@demo.local", "wrong-password")).StatusCode);
        Assert.Equal(1, spy.Verifications);
    }

    [Fact]
    public async Task Unknown_email_and_wrong_password_responses_are_indistinguishable()
    {
        var client = factory.CreateClient();
        var unknown = await Login(client, "nobody@demo.local", "irrelevant-password");
        var wrong = await Login(client, "claimant.sg@demo.local", "wrong-password");

        Assert.Equal(unknown.StatusCode, wrong.StatusCode);
        Assert.Equal(unknown.Content.Headers.ContentType?.ToString(), wrong.Content.Headers.ContentType?.ToString());
        Assert.Equal(Normalise(await unknown.Content.ReadAsStringAsync()), Normalise(await wrong.Content.ReadAsStringAsync()));
    }

    // Everything except the per-request traceId must be identical.
    private static string Normalise(string json) =>
        JsonSerializer.Serialize(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!
            .Where(kv => kv.Key != "traceId").OrderBy(kv => kv.Key).ToDictionary());
}

public sealed class LoginRateLimitFactory : ApiFactory
{
    public LoginRateLimitFactory() => LoginPermitLimit = 3;
}

public sealed class LoginRateLimitTests(LoginRateLimitFactory factory) : IClassFixture<LoginRateLimitFactory>
{
    [Fact]
    public async Task Login_is_rate_limited_with_a_problem_response()
    {
        var client = factory.CreateClient();
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", new { email = "nobody@demo.local", password = "x" })).StatusCode);

        var limited = await client.PostAsJsonAsync("/api/auth/login", new { email = "claimant.sg@demo.local", password = factory.DemoPassword });
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
        Assert.True(limited.Headers.RetryAfter is not null);

        // Other endpoints are not affected by the login limiter.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }
}
