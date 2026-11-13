using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Banking;

public sealed class BankTransactionConfiguration : IEntityTypeConfiguration<BankTransaction>
{
    public void Configure(EntityTypeBuilder<BankTransaction> builder)
    {
        builder.Property(e => e.Movement).HasMaxLength(500).IsRequired();
        builder.Property(e => e.Details).HasMaxLength(1000).IsRequired();
        builder.Property(e => e.Fingerprint).HasMaxLength(64).IsRequired();
        builder.Property(e => e.Status).HasConversion<string>().IsRequired();

        builder.HasIndex(e => new { e.BankAccountId, e.Fingerprint }).IsUnique();
        builder.HasIndex(e => e.ImportId);
        builder.HasIndex(e => e.CategoryId);

        builder.HasOne(e => e.BankAccount)
            .WithMany(e => e.Transactions)
            .HasForeignKey(e => e.BankAccountId);
        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(e => e.ReviewedByMemberId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<LedgerCategory>()
            .WithMany()
            .HasForeignKey(e => e.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
