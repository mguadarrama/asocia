using Asocia.Core.Ledger;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Ledger;

public sealed class LedgerCategoryConfiguration : IEntityTypeConfiguration<LedgerCategory>
{
    public void Configure(EntityTypeBuilder<LedgerCategory> builder)
    {
        builder.Property(e => e.Name).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Kind).HasConversion<string>().IsRequired();

        builder.HasIndex(e => e.Name).IsUnique();
        builder.HasIndex(e => new { e.Kind, e.SortOrder });
    }
}
