using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Ledger;

public sealed class SupportingDocumentConfiguration
    : IEntityTypeConfiguration<SupportingDocument>
{
    public void Configure(EntityTypeBuilder<SupportingDocument> builder)
    {
        builder.Property(d => d.OriginalFileName).HasMaxLength(255).IsRequired();
        builder.Property(d => d.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(d => d.StoredFileName).HasMaxLength(100).IsRequired();
        builder.Property(d => d.Notes).HasMaxLength(1000);
        builder.Property(d => d.SenderEmail).HasMaxLength(320);

        // El estado se deduce del vinculo: no hay columna.
        builder.Ignore(d => d.Status);

        // Un justificante va al banco o a la caja, nunca a los dos. Sin
        // vinculo esta pendiente.
        builder.ToTable(t => t.HasCheckConstraint(
            "CK_SupportingDocuments_OneTarget",
            "BankTransactionId IS NULL OR CashEntryId IS NULL"));

        builder.HasIndex(d => d.BankTransactionId);
        builder.HasIndex(d => d.CashEntryId);
        builder.HasIndex(d => d.UploadedAtUtc);

        builder.HasOne(d => d.BankTransaction)
            .WithMany()
            .HasForeignKey(d => d.BankTransactionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.CashEntry)
            .WithMany()
            .HasForeignKey(d => d.CashEntryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(d => d.UploadedByMemberId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
