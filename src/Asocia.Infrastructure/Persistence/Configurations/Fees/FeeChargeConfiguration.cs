using Asocia.Core.Fees;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Fees;

public sealed class FeeChargeConfiguration : IEntityTypeConfiguration<FeeCharge>
{
    public void Configure(EntityTypeBuilder<FeeCharge> builder)
    {
        builder.Property(e => e.Concept).HasMaxLength(200).IsRequired();
        builder.Property(e => e.CancelReason).HasMaxLength(500);

        // Las cuotas extraordinarias pueden repetirse con PeriodStart nulo,
        // asi que el indice solo es unico cuando PeriodStart no es nulo.
        builder.HasIndex(e => new { e.MemberId, e.FeeTypeId, e.PeriodStart })
            .IsUnique()
            .HasFilter("PeriodStart IS NOT NULL");

        // Un socio solo puede tener una cuota mensual recurrente no anulada
        // por mes, sea cual sea el tipo (cambiar de tipo no duplica meses).
        // Las cuotas periódicas generadas a mano (IsRecurring = 0) y las
        // anuladas quedan fuera del índice.
        builder.HasIndex(e => new { e.MemberId, e.PeriodStart })
            .IsUnique()
            .HasDatabaseName("IX_FeeCharges_Member_Period_Monthly")
            .HasFilter("IsRecurring = 1 AND PeriodStart IS NOT NULL AND CancelledAtUtc IS NULL");

        builder.HasOne(e => e.Member)
            .WithMany()
            .HasForeignKey(e => e.MemberId);
        builder.HasOne(e => e.FeeType)
            .WithMany(e => e.Charges)
            .HasForeignKey(e => e.FeeTypeId);

        builder.HasMany(e => e.Payments)
            .WithOne(e => e.FeeCharge)
            .HasForeignKey(e => e.FeeChargeId);
    }
}
