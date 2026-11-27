using Confluent.Kafka;
using ClaimsPlatform.Infrastructure.Persistence;

namespace ClaimsPlatform.Infrastructure.Messaging;

/// <summary>Publishes one stored outbox row. Completes only when the broker has acknowledged the write; throws otherwise.</summary>
public interface IIntegrationEventPublisher
{
    Task PublishAsync(OutboxMessage message, CancellationToken ct);
}

/// <summary>
/// Kafka publisher (Confluent.Kafka). Topic claims.lifecycle.v1, key = claimId (per-claim partition ordering, §9),
/// value = the stored JSON envelope unchanged, headers = eventId/eventType/schemaVersion.
/// acks=all with an idempotent producer avoids broker-side duplicates from producer retries; end-to-end delivery is
/// still at-least-once because the outbox row is marked only after acknowledgement.
/// </summary>
public sealed class KafkaIntegrationEventPublisher : IIntegrationEventPublisher, IDisposable
{
    private readonly IProducer<string, string> _producer;
    private readonly string _topic;

    public KafkaIntegrationEventPublisher(MessagingOptions options)
    {
        var config = new ProducerConfig(options.Kafka.Settings)
        {
            BootstrapServers = options.Kafka.BootstrapServers,
            Acks = Acks.All,
            EnableIdempotence = true,
            MessageTimeoutMs = options.Kafka.MessageTimeoutMs,
            ClientId = "claims-platform-outbox",
        };
        _producer = new ProducerBuilder<string, string>(config).Build();
        _topic = options.Kafka.Topic;
    }

    public async Task PublishAsync(OutboxMessage message, CancellationToken ct)
    {
        var headers = new Headers
        {
            { "eventId", System.Text.Encoding.UTF8.GetBytes(message.Id.ToString()) },
            { "eventType", System.Text.Encoding.UTF8.GetBytes(message.EventType) },
            { "schemaVersion", "1"u8.ToArray() },
        };
        var result = await _producer.ProduceAsync(_topic,
            new Message<string, string> { Key = message.AggregateId.ToString(), Value = message.Payload, Headers = headers }, ct);
        if (result.Status != PersistenceStatus.Persisted)
            throw new InvalidOperationException($"Kafka did not confirm persistence (status {result.Status}).");
    }

    public void Dispose()
    {
        _producer.Flush(TimeSpan.FromSeconds(5));
        _producer.Dispose();
    }
}
