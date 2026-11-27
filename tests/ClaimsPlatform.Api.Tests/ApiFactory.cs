using System.Security.Cryptography;
using ClaimsPlatform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace ClaimsPlatform.Api.Tests;

/// <summary>
/// Runs the real API against a throwaway SQLite file. Secrets are generated per run at test time, never hard-coded,
/// and supplied via host settings exactly as user-secrets / environment variables would supply them.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"claims-test-{Guid.NewGuid():N}.db");

    public string DemoPassword { get; } = "T-" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));
    public string? SigningKey { get; init; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
    public string EnvironmentName { get; init; } = "Testing";
    /// <summary>High by default so ordinary tests never hit the login limiter; the limiter has its own tests.</summary>
    public int LoginPermitLimit { get; init; } = 1000;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(EnvironmentName);
        builder.UseSetting("ConnectionStrings:Claims", $"Data Source={_dbPath}");
        builder.UseSetting("Jwt:SigningKey", SigningKey ?? string.Empty);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Seed:Enabled", "true");
        builder.UseSetting("Seed:DemoUserPassword", DemoPassword);
        builder.UseSetting("RateLimiting:Login:PermitLimit", LoginPermitLimit.ToString());
    }

    public AppDbContext NewDbContext() => Services.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>();

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();
        foreach (var f in new[] { _dbPath, _dbPath + "-wal", _dbPath + "-shm" }) if (File.Exists(f)) File.Delete(f);
    }
}

public sealed class DevelopmentApiFactory : ApiFactory
{
    public DevelopmentApiFactory() => EnvironmentName = "Development";
}
