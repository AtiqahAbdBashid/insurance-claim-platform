using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace ClaimsPlatform.Api.Tests;

public sealed class AuthAndApiFoundationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private sealed record UserDto(Guid Id, string Email, string FullName, string Role, string MarketCode, string[] AuthorisedMarkets);
    private sealed record LoginDto(string AccessToken, DateTimeOffset ExpiresAt, UserDto User);

    private async Task<HttpResponseMessage> Login(HttpClient client, string email, string password) =>
        await client.PostAsJsonAsync("/api/auth/login", new { email, password });

    [Fact]
    public async Task Health_endpoint_reports_healthy()
    {
        var response = await factory.CreateClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("claimant.sg@demo.local", "Claimant", new[] { "SG" })]
    [InlineData("officer2.sg@demo.local", "ClaimsOfficer", new[] { "SG" })]
    [InlineData("MANAGER.SEA@demo.local", "Manager", new[] { "SG", "ID", "MY", "TH" })] // email is case-insensitive
    public async Task Login_succeeds_and_me_reflects_role_and_authorised_markets(string email, string role, string[] markets)
    {
        var client = factory.CreateClient();
        var response = await Login(client, email, factory.DemoPassword);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = (await response.Content.ReadFromJsonAsync<LoginDto>())!;
        Assert.False(string.IsNullOrWhiteSpace(login.AccessToken));
        Assert.InRange(login.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(55), DateTimeOffset.UtcNow.AddMinutes(61));
        Assert.Equal(role, login.User.Role);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        var me = (await client.GetFromJsonAsync<UserDto>("/api/auth/me"))!;
        Assert.Equal(role, me.Role);
        Assert.Equal(markets, me.AuthorisedMarkets);
    }

    [Theory]
    [InlineData("claimant.sg@demo.local", "wrong-password")]
    [InlineData("nobody@demo.local", "wrong-password")]
    public async Task Login_failure_is_a_generic_401_problem(string email, string password)
    {
        var response = await Login(factory.CreateClient(), email, password);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Invalid email or password.", body.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Login_with_missing_fields_is_a_400_validation_problem()
    {
        var response = await Login(factory.CreateClient(), "", "");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("errors").TryGetProperty("email", out _));
    }

    [Fact]
    public async Task Protected_endpoints_require_a_valid_token()
    {
        var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/markets")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-real-token");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Token_signed_with_a_different_key_is_rejected()
    {
        using var other = new ApiFactory(); // independent signing key and database
        var foreign = (await (await Login(other.CreateClient(), "claimant.sg@demo.local", other.DemoPassword)).Content.ReadFromJsonAsync<LoginDto>())!;
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", foreign.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Markets_endpoint_returns_the_six_configured_markets()
    {
        var client = factory.CreateClient();
        var login = (await (await Login(client, "officer.sg@demo.local", factory.DemoPassword)).Content.ReadFromJsonAsync<LoginDto>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        var markets = await client.GetFromJsonAsync<JsonElement>("/api/markets");
        Assert.Equal(["SG", "MY", "HK", "AU", "TH", "ID"], markets.EnumerateArray().Select(m => m.GetProperty("code").GetString()!).ToArray());
        Assert.All(markets.EnumerateArray(), m => Assert.Equal(2, m.GetProperty("currencyDecimals").GetInt32()));
    }

    [Fact]
    public async Task Unknown_routes_return_problem_details()
    {
        var response = await factory.CreateClient().GetAsync("/api/does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("too-short-key")]
    public void Api_refuses_to_start_without_a_strong_signing_key(string? key)
    {
        using var insecure = new ApiFactory { SigningKey = key };
        var ex = Assert.ThrowsAny<Exception>(() => insecure.CreateClient());
        Assert.Contains("Jwt:SigningKey", ex.ToString());
    }
}

public sealed class DevelopmentDocumentationTests(DevelopmentApiFactory factory) : IClassFixture<DevelopmentApiFactory>
{
    [Fact]
    public async Task OpenApi_document_and_swagger_ui_are_served_in_development()
    {
        var client = factory.CreateClient();
        var doc = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        Assert.True(doc.GetProperty("paths").TryGetProperty("/api/auth/login", out _));
        Assert.True(doc.GetProperty("components").GetProperty("securitySchemes").TryGetProperty("Bearer", out _));

        var ui = await client.GetAsync("/swagger/index.html");
        Assert.Equal(HttpStatusCode.OK, ui.StatusCode);
    }

    [Fact]
    public async Task Cors_allows_the_local_angular_dev_server()
    {
        var request = new HttpRequestMessage(HttpMethod.Options, "/api/auth/login");
        request.Headers.Add("Origin", "http://localhost:4200");
        request.Headers.Add("Access-Control-Request-Method", "POST");
        var response = await factory.CreateClient().SendAsync(request);
        Assert.Equal("http://localhost:4200", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }
}
