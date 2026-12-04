using Asocia.Core.Audit;
using Asocia.Core.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Audit;

public sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.Property(e => e.ActorRoles).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Action).HasMaxLength(100).IsRequired();
        builder.Property(e => e.TargetType).HasMaxLength(200);
        builder.Property(e => e.TargetId).HasMaxLength(100);
        builder.Property(e => e.Details).HasMaxLength(500);

        // La pantalla lee siempre de la mas reciente a la mas antigua.
        builder.HasIndex(e => e.OccurredAtUtc);

        // Borrar una cuenta no puede romper el registro: la entrada se queda
        // sin actor, con los roles que tenia.
        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(e => e.ActorMemberId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
