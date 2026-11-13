using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Ledger;

public sealed class CashEntryConfiguration : IEntityTypeConfiguration<CashEntry>
{
    public void Configure(EntityTypeBuilder<CashEntry> builder)
    {
        builder.Property(e => e.Description).HasMaxLength(300).IsRequired();
        builder.ToTable(t => t.HasCheckConstraint("CK_CashEntries_NonZeroAmount", "Amount <> 0"));

        builder.HasIndex(e => new { e.CashAccountId, e.Date });
        builder.HasIndex(e => e.CategoryId);

        // Un pago de cuota solo puede estar en un apunte de caja.
        builder.HasIndex(e => e.FeePaymentId)
            .IsUnique()
            .HasFilter("FeePaymentId IS NOT NULL");

        builder.HasOne(e => e.Category)
            .WithMany()
            .HasForeignKey(e => e.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.FeePayment)
            .WithMany()
            .HasForeignKey(e => e.FeePaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(e => e.CreatedByMemberId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
