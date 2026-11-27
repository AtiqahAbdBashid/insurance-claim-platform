using ClaimsPlatform.Infrastructure.Persistence;
using ClaimsPlatform.Infrastructure.Seed;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ClaimsPlatform.Infrastructure;

public static class InfrastructureModule
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Claims")
            ?? throw new InvalidOperationException("ConnectionStrings:Claims is not configured.");

        services.AddDbContext<AppDbContext>(o => o.UseSqlite(connectionString));
        // Modules depend on DbContext (Set<T>()) rather than on Infrastructure: no generic repositories (D13).
        services.AddScoped<DbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddSingleton<ClaimsPlatform.Modules.Claims.Persistence.IClaimNumberConflictDetector, SqliteClaimNumberConflictDetector>();

        services.AddSingleton(configuration.GetSection("Seed").Get<SeedOptions>() ?? new SeedOptions());
        services.AddScoped<DemoDataSeeder>();

        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
        return services;
    }

    /// <summary>Applies migrations and seeds when enabled by configuration (on in Development, off by default).</summary>
    public static async Task InitialiseDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var config = app.Configuration;
        if (config.GetValue<bool>("Database:MigrateOnStartup"))
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
        if (scope.ServiceProvider.GetRequiredService<SeedOptions>().Enabled)
            await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync();
    }
}

internal sealed class DatabaseHealthCheck(AppDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        await db.Database.CanConnectAsync(ct)
            ? HealthCheckResult.Healthy("Database reachable.")
            : HealthCheckResult.Unhealthy("Database unreachable.");
}
