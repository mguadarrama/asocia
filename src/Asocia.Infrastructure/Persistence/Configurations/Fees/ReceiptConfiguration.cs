using Asocia.Core.Fees;
using Asocia.Core.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Fees;

public sealed class ReceiptConfiguration : IEntityTypeConfiguration<Receipt>
{
    public void Configure(EntityTypeBuilder<Receipt> builder)
    {
        builder.Property(e => e.Number).HasMaxLength(20).IsRequired();
        builder.Property(e => e.Status).HasConversion<string>().IsRequired();
        builder.Property(e => e.CancelReason).HasMaxLength(500);
        builder.Property(e => e.EntityName).HasMaxLength(500).IsRequired();
        builder.Property(e => e.EntityTaxId).HasMaxLength(64);
        builder.Property(e => e.MemberName).HasMaxLength(500).IsRequired();
        builder.Property(e => e.MemberNationalId).HasMaxLength(64);
        builder.Property(e => e.Concept).HasMaxLength(200).IsRequired();
        builder.Property(e => e.PaymentMethod).HasConversion<string>().IsRequired();
        builder.Property(e => e.PaymentsDetail).HasMaxLength(4000).IsRequired();
        builder.Property(e => e.Culture).HasMaxLength(16).IsRequired();

        // El número nunca se reutiliza, ni dentro de un año ni en total.
        builder.HasIndex(e => e.Number).IsUnique();
        builder.HasIndex(e => new { e.Year, e.Sequence }).IsUnique();

        // Una cuota tiene como mucho un recibo emitido. Los anulados
        // conservan su número y pueden compartir cuota.
        builder.HasIndex(e => e.FeeChargeId)
            .IsUnique()
            .HasFilter("Status = 'Issued'");

        builder.HasOne(e => e.FeeCharge)
            .WithMany()
            .HasForeignKey(e => e.FeeChargeId);
        builder.HasOne(e => e.Member)
            .WithMany()
            .HasForeignKey(e => e.MemberId);
    }
}
