using System.Collections.Concurrent;
using System.Diagnostics;
using ClaimsPlatform.Infrastructure.Messaging;
using ClaimsPlatform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClaimsPlatform.Api.Tests;

/// <summary>Test double for the publisher boundary. NOT Kafka: it records what would have been sent.</summary>
public sealed class FakePublisher : IIntegrationEventPublisher
{
    public ConcurrentQueue<OutboxMessage> Published { get; } = new();
    public int FailNext;               // fail this many calls, then succeed
    public bool BlockUntilCancelled;   // simulate a hanging broker call
    public int Calls;

    public async Task PublishAsync(OutboxMessage message, CancellationToken ct)
    {
        Interlocked.Increment(ref Calls);
        if (BlockUntilCancelled) await Task.Delay(Timeout.Infinite, ct);
        if (FailNext > 0) { FailNext--; throw new InvalidOperationException("Simulated broker outage."); }
        Published.Enqueue(message);
    }
}

public class FakePublisherFactory : ApiFactory
{
    public FakePublisher Publisher { get; } = new();
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<IIntegrationEventPublisher>(Publisher);
            s.AddScoped<OutboxProcessor>();
        });
    }

    public async Task<OutboxBatchResult> ProcessAsync(CancellationToken ct = default)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(ct);
    }

    public async Task<List<OutboxMessage>> RowsAsync()
    {
        await using var db = NewDbContext();
        return await db.OutboxMessages.AsNoTracking().OrderBy(m => m.OccurredAt).ToListAsync();
    }
}

/// <summary>Outbox processor with a fake publisher (publisher boundary only; no real broker).</summary>
public sealed class OutboxProcessorTests
{
    [Fact]
    public async Task Publishes_in_order_and_marks_processed_only_after_success()
    {
        using var f = new FakePublisherFactory();
        var claim = await (await (await f.As("claimant.sg")).Submit("321.50")).Json();
        Assert.All(await f.RowsAsync(), r => Assert.Null(r.ProcessedAt)); // committed, not yet published

        var result = await f.ProcessAsync();
        Assert.Equal((1, 0, 0), (result.Published, result.Failed, result.Remaining));
        var sent = Assert.Single(f.Publisher.Published);
        var row = Assert.Single(await f.RowsAsync());
        Assert.Equal(row.Id, sent.Id);                              // eventId = outbox row id = consumer idempotency key
        Assert.Equal(claim.Id(), sent.AggregateId);                 // Kafka message key
        Assert.Contains($"\"eventId\":\"{row.Id}\"", sent.Payload);
        Assert.Contains("\"claimedAmount\":\"321.50\"", sent.Payload); // decimal string preserved
        Assert.NotNull(row.ProcessedAt);

        Assert.Equal((0, 0, 0), (await f.ProcessAsync()) is var again ? (again.Published, again.Failed, again.Remaining) : default);
        Assert.Single(f.Publisher.Published); // processed rows are never re-sent by later passes
    }

    [Fact]
    public async Task Failure_leaves_messages_pending_stops_the_pass_and_is_retried()
    {
        using var f = new FakePublisherFactory();
        var claimant = await f.As("claimant.sg");
        await claimant.Submit("10.00");
        await claimant.Submit("20.00");
        f.Publisher.FailNext = 1;

        var failed = await f.ProcessAsync();
        Assert.Equal((0, 1, 2), (failed.Published, failed.Failed, failed.Remaining));
        Assert.Equal(1, f.Publisher.Calls); // stopped at the first failure: the later event was not published out of order
        var rows = await f.RowsAsync();
        Assert.All(rows, r => Assert.Null(r.ProcessedAt));
        Assert.Equal(1, rows[0].Attempts);
        Assert.Equal("InvalidOperationException: Simulated broker outage.", rows[0].LastError);

        var retried = await f.ProcessAsync();
        Assert.Equal((2, 0, 0), (retried.Published, retried.Failed, retried.Remaining));
        Assert.All(await f.RowsAsync(), r => { Assert.NotNull(r.ProcessedAt); Assert.Null(r.LastError); });
        Assert.Equal(rows.Select(r => r.Id), f.Publisher.Published.Select(m => m.Id)); // original order kept
    }

    [Fact]
    public async Task Cancellation_stops_promptly_and_leaves_messages_pending()
    {
        using var f = new FakePublisherFactory();
        await (await f.As("claimant.sg")).Submit("15.00");
        f.Publisher.BlockUntilCancelled = true;

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var sw = Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.ProcessAsync(cts.Token));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));
        var row = Assert.Single(await f.RowsAsync());
        Assert.Null(row.ProcessedAt);
        Assert.Equal(0, row.Attempts); // shutdown is not counted as a publish failure
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 10)]
    [InlineData(3, 40)]
    [InlineData(10, 300)]  // capped
    [InlineData(1000, 300)]
    public void Retry_backoff_is_exponential_and_bounded(int failures, int expectedSeconds) =>
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), new DispatcherOptions { PollIntervalSeconds = 5, MaxBackoffSeconds = 300 }.NextDelay(failures));
}

/// <summary>The hosted BackgroundService end to end, still with the fake publisher.</summary>
public sealed class OutboxDispatcherHostTests
{
    private sealed class EnabledFactory : FakePublisherFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("Messaging:Provider", "Kafka");             // registers the dispatcher...
            builder.UseSetting("Messaging:Dispatcher:Enabled", "true");
            builder.UseSetting("Messaging:Dispatcher:PollIntervalSeconds", "1"); // ...but the fake replaces the Kafka publisher
        }
    }

    [Fact]
    public async Task Dispatcher_publishes_lifecycle_events_in_the_background_and_shuts_down_gracefully()
    {
        var f = new EnabledFactory();
        var claimant = await f.As("claimant.sg");
        var officer = await f.As("officer.sg");
        var claim = await (await claimant.Submit("99.00")).Json();
        claim = await (await officer.Act(claim.Id(), "assign", new { officerId = await f.UserId("officer.sg"), version = claim.Version() })).Json();
        await officer.Act(claim.Id(), "reject", new { decisionExplanation = "Not covered.", version = claim.Version() });

        var sw = Stopwatch.StartNew();
        while (f.Publisher.Published.Count < 5 && sw.Elapsed < TimeSpan.FromSeconds(15)) await Task.Delay(100);
        Assert.Equal(["ClaimAssigned", "ClaimDecisionMade", "ClaimStatusChanged", "ClaimStatusChanged", "ClaimSubmitted"],
            f.Publisher.Published.Select(m => m.EventType).Order().ToArray());
        Assert.All(await f.RowsAsync(), r => Assert.NotNull(r.ProcessedAt));

        var stop = Stopwatch.StartNew();
        f.Dispose(); // host shutdown cancels the dispatcher loop
        Assert.True(stop.Elapsed < TimeSpan.FromSeconds(10), $"shutdown took {stop.Elapsed}");
    }
}

/// <summary>REAL Confluent.Kafka producer against an unreachable broker (no broker exists in this environment).</summary>
public sealed class KafkaUnavailableTests
{
    private sealed class UnreachableKafkaFactory : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("Messaging:Provider", "Kafka");
            builder.UseSetting("Messaging:Dispatcher:Enabled", "false");        // drive the processor directly
            builder.UseSetting("Messaging:Kafka:BootstrapServers", "127.0.0.1:1"); // nothing listens here
            builder.UseSetting("Messaging:Kafka:MessageTimeoutMs", "2000");
        }
    }

    [Fact]
    public async Task Claims_still_succeed_and_events_stay_pending_when_kafka_is_down()
    {
        using var f = new UnreachableKafkaFactory();
        var response = await (await f.As("claimant.sg")).Submit("250.00");
        Assert.Equal(System.Net.HttpStatusCode.Created, response.StatusCode); // synchronous path never touches Kafka

        await using var scope = f.Services.CreateAsyncScope();
        Assert.IsType<KafkaIntegrationEventPublisher>(scope.ServiceProvider.GetRequiredService<IIntegrationEventPublisher>());
        var result = await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(CancellationToken.None);

        Assert.Equal((0, 1, 1), (result.Published, result.Failed, result.Remaining));
        await using var db = f.NewDbContext();
        var row = await db.OutboxMessages.SingleAsync();
        Assert.Null(row.ProcessedAt);           // committed event retained for later publication
        Assert.Equal(1, row.Attempts);
        Assert.StartsWith("ProduceException", row.LastError);
    }
}
