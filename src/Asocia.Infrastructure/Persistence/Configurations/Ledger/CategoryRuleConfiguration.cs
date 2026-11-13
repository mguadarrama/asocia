using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Ledger;

public sealed class CategoryRuleConfiguration : IEntityTypeConfiguration<CategoryRule>
{
    public void Configure(EntityTypeBuilder<CategoryRule> builder)
    {
        // Las claves son el texto ya normalizado del movimiento: como mucho
        // el mismo tamano que las columnas de origen.
        builder.Property(e => e.MovementKey).HasMaxLength(500).IsRequired();
        builder.Property(e => e.DetailsKey).HasMaxLength(1000);

        builder.HasIndex(e => new { e.MovementKey, e.DetailsKey }).IsUnique();
        builder.HasIndex(e => e.CategoryId);

        builder.HasOne(e => e.Category)
            .WithMany(c => c.Rules)
            .HasForeignKey(e => e.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(e => e.CreatedByMemberId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
