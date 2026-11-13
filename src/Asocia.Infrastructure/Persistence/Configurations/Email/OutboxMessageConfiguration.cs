using Asocia.Core.Email;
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
    }
}
