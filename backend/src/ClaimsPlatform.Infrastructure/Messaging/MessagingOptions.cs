namespace ClaimsPlatform.Infrastructure.Messaging;

/// <summary>Bound from configuration section "Messaging" (ARCHITECTURE.md §9). Broker credentials come only from user-secrets or environment variables.</summary>
public sealed class MessagingOptions
{
    /// <summary>"None" (default: dispatch off, events stay in the outbox) or "Kafka".</summary>
    public string Provider { get; set; } = "None";
    public DispatcherOptions Dispatcher { get; set; } = new();
    public KafkaOptions Kafka { get; set; } = new();

    public bool DispatchEnabled => Dispatcher.Enabled && string.Equals(Provider, "Kafka", StringComparison.OrdinalIgnoreCase);
}

public sealed class DispatcherOptions
{
    public bool Enabled { get; set; }
    public int BatchSize { get; set; } = 50;
    public int PollIntervalSeconds { get; set; } = 5;
    public int MaxBackoffSeconds { get; set; } = 300;

    /// <summary>Delay before the next poll: the poll interval when healthy; doubles per consecutive failure, capped.</summary>
    public TimeSpan NextDelay(int consecutiveFailures)
    {
        var baseSeconds = Math.Max(1, PollIntervalSeconds);
        if (consecutiveFailures <= 0) return TimeSpan.FromSeconds(baseSeconds);
        var seconds = baseSeconds * Math.Pow(2, Math.Min(consecutiveFailures, 16));
        return TimeSpan.FromSeconds(Math.Min(seconds, Math.Max(baseSeconds, MaxBackoffSeconds)));
    }
}

public sealed class KafkaOptions
{
    public string BootstrapServers { get; set; } = "localhost:9092";
    public string Topic { get; set; } = Modules.Claims.Contracts.ClaimIntegrationEvents.Topic;
    /// <summary>How long one publish may wait for broker acknowledgement before failing (and staying pending).</summary>
    public int MessageTimeoutMs { get; set; } = 10000;
    /// <summary>Optional extra librdkafka settings (e.g. security.protocol, sasl.*). Supply secrets via user-secrets/env, never appsettings.</summary>
    public Dictionary<string, string> Settings { get; set; } = [];
}
