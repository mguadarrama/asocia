using Asocia.Core.Email;
using Asocia.Core.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Email;

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.Property(e => e.ToAddress).HasMaxLength(254).IsRequired();
        builder.Property(e => e.ToName).HasMaxLength(200);
        builder.Property(e => e.Subject).HasMaxLength(300).IsRequired();
        builder.Property(e => e.Category).HasMaxLength(50).IsRequired();
        // Priority se guarda como entero a proposito (ver EmailPriority):
        // la cola ordena por Priority en SQL.
        builder.Property(e => e.Priority).IsRequired();
        builder.Property(e => e.Status).HasConversion<string>().IsRequired();
        builder.Property(e => e.LastError).HasMaxLength(2000);

        builder.HasIndex(e => new { e.Status, e.Priority, e.NotBeforeUtc });

        // Vínculo con el socio destinatario. Si algún día se borra una
        // cuenta técnica, el mensaje pierde el vínculo pero no impide el
        // borrado: los emails no son un registro contable.
        builder.HasIndex(e => e.MemberId);
        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(e => e.MemberId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
