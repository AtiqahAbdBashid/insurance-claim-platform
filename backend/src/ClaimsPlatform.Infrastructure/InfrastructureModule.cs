using ClaimsPlatform.Infrastructure.Persistence;
using ClaimsPlatform.Infrastructure.Messaging;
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

        // Event publishing (D38). Off by default: the app runs without Kafka and events wait in the outbox.
        var messaging = configuration.GetSection("Messaging").Get<MessagingOptions>() ?? new MessagingOptions();
        services.AddSingleton(messaging);
        // The processor is registered only together with a real publisher. With Provider=None nothing can publish, so
        // nothing is registered (and nothing could ever mark an event as published).
        if (string.Equals(messaging.Provider, "Kafka", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IIntegrationEventPublisher, KafkaIntegrationEventPublisher>();
            services.AddScoped<OutboxProcessor>();
        }
        if (messaging.DispatchEnabled)
            services.AddHostedService<OutboxDispatcher>();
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

        var messaging = scope.ServiceProvider.GetRequiredService<MessagingOptions>();
        var log = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>().CreateLogger("ClaimsPlatform.Messaging");
        if (messaging.DispatchEnabled)
            Microsoft.Extensions.Logging.LoggerExtensions.LogInformation(log, "Outbox dispatch ENABLED: publishing to Kafka {Servers}, topic {Topic}.", messaging.Kafka.BootstrapServers, messaging.Kafka.Topic);
        else
            Microsoft.Extensions.Logging.LoggerExtensions.LogInformation(log, "Outbox dispatch DISABLED (Messaging:Provider={Provider}, Dispatcher:Enabled={Enabled}). Events are retained in OutboxMessages and NOT published.", messaging.Provider, messaging.Dispatcher.Enabled);
    }
}

internal sealed class DatabaseHealthCheck(AppDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        await db.Database.CanConnectAsync(ct)
            ? HealthCheckResult.Healthy("Database reachable.")
            : HealthCheckResult.Unhealthy("Database unreachable.");
}
