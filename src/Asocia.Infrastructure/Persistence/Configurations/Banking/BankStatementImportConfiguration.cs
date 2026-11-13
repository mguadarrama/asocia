using Asocia.Core.Banking;
using Asocia.Core.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Banking;

public sealed class BankStatementImportConfiguration : IEntityTypeConfiguration<BankStatementImport>
{
    public void Configure(EntityTypeBuilder<BankStatementImport> builder)
    {
        builder.Property(e => e.OriginalFileName).HasMaxLength(255).IsRequired();
        builder.Property(e => e.FileSha256).HasMaxLength(64).IsRequired();

        builder.HasOne(e => e.BankAccount)
            .WithMany(e => e.Imports)
            .HasForeignKey(e => e.BankAccountId);
        builder.HasMany(e => e.Transactions)
            .WithOne(e => e.Import)
            .HasForeignKey(e => e.ImportId);
        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(e => e.ImportedByMemberId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
