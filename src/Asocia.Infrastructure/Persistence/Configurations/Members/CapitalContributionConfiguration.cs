using Asocia.Core.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Members;

public sealed class CapitalContributionConfiguration
    : IEntityTypeConfiguration<CapitalContribution>
{
    public void Configure(EntityTypeBuilder<CapitalContribution> builder)
    {
        builder.Property(e => e.Concept).HasMaxLength(500);
        builder.HasIndex(e => e.MemberId);

        // Una aportacion de cero no significa nada: ni alta ni correccion.
        builder.ToTable(t =>
            t.HasCheckConstraint("CK_CapitalContributions_NotZero", "Amount <> 0"));

        builder.HasOne(e => e.Member)
            .WithMany()
            .HasForeignKey(e => e.MemberId);
        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(e => e.RecordedByMemberId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
