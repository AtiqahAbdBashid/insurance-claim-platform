using ClaimsPlatform.Modules.Claims.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClaimsPlatform.Modules.Claims.Persistence;

public sealed class ClaimConfiguration : IEntityTypeConfiguration<Claim>
{
    public void Configure(EntityTypeBuilder<Claim> b)
    {
        b.ToTable("Claims");
        b.HasKey(c => c.Id);
        b.Property(c => c.Id).ValueGeneratedNever();
        b.Property(c => c.ClaimNumber).HasMaxLength(20).IsRequired();
        b.HasIndex(c => c.ClaimNumber).IsUnique(); // D16: uniqueness guaranteed by the database
        b.Property(c => c.ClaimType).HasConversion<string>().HasMaxLength(20);
        b.Property(c => c.MarketCode).HasMaxLength(2).IsRequired();
        b.Property(c => c.CurrencyCode).HasMaxLength(3).IsRequired();
        b.Property(c => c.PolicyNumber).HasMaxLength(Claim.MaxPolicyNumberLength).IsRequired();
        b.Property(c => c.Description).HasMaxLength(Claim.MaxTextLength).IsRequired();
        // D10/§6.3.2: SQLite stores TEXT and does not enforce this; domain rules enforce scale.
        b.Property(c => c.ClaimedAmount).HasPrecision(18, 4);
        b.Property(c => c.ApprovedAmount).HasPrecision(18, 4);
        b.Property(c => c.Status).HasConversion<string>().HasMaxLength(30);
        b.Property(c => c.DecisionExplanation).HasMaxLength(Claim.MaxTextLength);
        b.Property(c => c.Version).IsConcurrencyToken(); // stale writes fail instead of overwriting silently

        b.HasMany(c => c.Activities).WithOne().HasForeignKey(a => a.ClaimId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(c => c.Activities).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Ignore(c => c.PendingEvents); // domain events are not columns; they become OutboxMessages on save

        b.HasIndex(c => new { c.MarketCode, c.Status });
        b.HasIndex(c => new { c.AssignedOfficerId, c.Status });
        b.HasIndex(c => c.ClaimantId);
        // FKs to Users and Markets are declared in Infrastructure (AppDbContext), which knows both modules.
    }
}

public sealed class ClaimActivityConfiguration : IEntityTypeConfiguration<ClaimActivity>
{
    public void Configure(EntityTypeBuilder<ClaimActivity> b)
    {
        b.ToTable("ClaimActivities");
        b.HasKey(a => a.Id);
        b.Property(a => a.Id).ValueGeneratedNever();
        b.Property(a => a.ActorRole).HasConversion<string>().HasMaxLength(20);
        b.Property(a => a.Action).HasConversion<string>().HasMaxLength(30);
        b.Property(a => a.FromStatus).HasConversion<string>().HasMaxLength(30);
        b.Property(a => a.ToStatus).HasConversion<string>().HasMaxLength(30);
        b.Property(a => a.Notes).HasMaxLength(Claim.MaxTextLength);
        b.Property(a => a.Visibility).HasConversion<string>().HasMaxLength(10);
        b.HasIndex(a => new { a.ClaimId, a.OccurredAt });
    }
}
