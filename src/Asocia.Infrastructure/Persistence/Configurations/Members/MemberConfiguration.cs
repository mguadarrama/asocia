using Asocia.Core.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Members;

public sealed class MemberConfiguration : IEntityTypeConfiguration<Member>
{
    public void Configure(EntityTypeBuilder<Member> builder)
    {
        builder.Property(e => e.FirstName).HasMaxLength(100).IsRequired();
        builder.Property(e => e.LastName).HasMaxLength(150).IsRequired();
        builder.Property(e => e.Email).HasMaxLength(254);
        builder.Property(e => e.Phone).HasMaxLength(30);
        builder.Property(e => e.NationalId).HasMaxLength(20);
        builder.Property(e => e.Address).HasMaxLength(300);
        builder.Property(e => e.CoHolderName).HasMaxLength(200);
        builder.Property(e => e.PreferredCulture).HasMaxLength(5);
        builder.Property(e => e.Alias).HasMaxLength(100);
        builder.Property(e => e.LeaveReason).HasConversion<string>();
        builder.Property(e => e.Notes).HasMaxLength(2000);
        builder.Property(e => e.SecurityStamp).HasMaxLength(36).IsRequired();

        // El número solo es único entre los socios reales: las cuentas
        // técnicas no tienen número y SQLite admite varios NULL en un
        // índice único, pero el filtro deja la intención explícita.
        builder.HasIndex(e => e.MemberNumber)
            .IsUnique()
            .HasFilter("\"MemberNumber\" IS NOT NULL");
        builder.HasIndex(e => e.Email).IsUnique();

        builder.HasMany(e => e.Roles)
            .WithOne(e => e.Member)
            .HasForeignKey(e => e.MemberId);
        builder.HasMany(e => e.PayerAliases)
            .WithOne(e => e.Member)
            .HasForeignKey(e => e.MemberId);

        builder.HasOne(e => e.RecurringFeeType)
            .WithMany()
            .HasForeignKey(e => e.RecurringFeeTypeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
