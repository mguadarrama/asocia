using Asocia.Core.Fees;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Fees;

public sealed class FeeTypeConfiguration : IEntityTypeConfiguration<FeeType>
{
    public void Configure(EntityTypeBuilder<FeeType> builder)
    {
        builder.Property(e => e.Name).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Kind).HasConversion<string>().IsRequired();
        builder.Property(e => e.Period).HasConversion<string>().IsRequired();
        builder.Property(e => e.Description).HasMaxLength(1000);
    }
}
