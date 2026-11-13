using Asocia.Core.Fees;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Fees;

public sealed class FeePaymentConfiguration : IEntityTypeConfiguration<FeePayment>
{
    public void Configure(EntityTypeBuilder<FeePayment> builder)
    {
        builder.Property(e => e.Method).HasConversion<string>().IsRequired();
        builder.Property(e => e.Notes).HasMaxLength(500);
        builder.ToTable(t => t.HasCheckConstraint("CK_FeePayments_PositiveAmount", "Amount > 0"));
        builder.HasIndex(e => e.FeeChargeId);
    }
}
