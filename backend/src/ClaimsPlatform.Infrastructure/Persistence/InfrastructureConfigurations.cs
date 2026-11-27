using ClaimsPlatform.SharedKernel.Markets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClaimsPlatform.Infrastructure.Persistence;

public sealed class MarketConfiguration : IEntityTypeConfiguration<Market>
{
    public void Configure(EntityTypeBuilder<Market> b)
    {
        b.ToTable("Markets");
        b.HasKey(m => m.Code);
        b.Property(m => m.Code).HasMaxLength(2);
        b.Property(m => m.Name).HasMaxLength(100).IsRequired();
        b.Property(m => m.CurrencyCode).HasMaxLength(3).IsRequired();
        b.Property(m => m.TimeZone).HasMaxLength(64).IsRequired();
    }
}

/// <summary>Transactional outbox row (D9, D19). Table created now; the dispatcher and event mapping arrive in milestone 5 (§14).</summary>
public sealed class OutboxMessage
{
    public Guid Id { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string MarketCode { get; set; } = string.Empty;
    public Guid AggregateId { get; set; }
    public string Payload { get; set; } = string.Empty;
    public DateTime OccurredAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> b)
    {
        b.ToTable("OutboxMessages");
        b.HasKey(m => m.Id);
        b.Property(m => m.Id).ValueGeneratedNever();
        b.Property(m => m.EventType).HasMaxLength(100).IsRequired();
        b.Property(m => m.MarketCode).HasMaxLength(2).IsRequired();
        b.Property(m => m.Payload).IsRequired();
        b.Property(m => m.LastError).HasMaxLength(2000);
        b.HasIndex(m => new { m.ProcessedAt, m.OccurredAt });
    }
}
