using ClaimsPlatform.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClaimsPlatform.Modules.Identity.Persistence;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("Users");
        b.HasKey(u => u.Id);
        b.Property(u => u.Id).ValueGeneratedNever();
        b.Property(u => u.Email).HasMaxLength(256).IsRequired();
        b.HasIndex(u => u.Email).IsUnique();
        b.Property(u => u.FullName).HasMaxLength(200).IsRequired();
        b.Property(u => u.PasswordHash).HasMaxLength(500).IsRequired();
        b.Property(u => u.Role).HasConversion<string>().HasMaxLength(20);
        b.Property(u => u.MarketCode).HasMaxLength(2).IsRequired();
        b.HasIndex(u => new { u.Role, u.MarketCode });
        b.HasMany(u => u.MarketAccess).WithOne().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(u => u.MarketAccess).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class UserMarketAccessConfiguration : IEntityTypeConfiguration<UserMarketAccess>
{
    public void Configure(EntityTypeBuilder<UserMarketAccess> b)
    {
        b.ToTable("UserMarketAccess");
        b.HasKey(m => new { m.UserId, m.MarketCode });
        b.Property(m => m.MarketCode).HasMaxLength(2);
    }
}
