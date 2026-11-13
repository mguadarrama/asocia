using Asocia.Core.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Members;

public sealed class MemberHistoryEntryConfiguration : IEntityTypeConfiguration<MemberHistoryEntry>
{
    public void Configure(EntityTypeBuilder<MemberHistoryEntry> builder)
    {
        builder.Property(e => e.Kind).HasConversion<string>().IsRequired();
        builder.Property(e => e.Details).HasMaxLength(1000);
        builder.HasIndex(e => e.MemberId);

        builder.HasOne(e => e.Member)
            .WithMany()
            .HasForeignKey(e => e.MemberId);
        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(e => e.ByMemberId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
