using Asocia.Core.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Members;

public sealed class MemberPayerAliasConfiguration : IEntityTypeConfiguration<MemberPayerAlias>
{
    public void Configure(EntityTypeBuilder<MemberPayerAlias> builder)
    {
        builder.Property(e => e.Text).HasMaxLength(200).IsRequired();
        builder.HasIndex(e => new { e.MemberId, e.Text }).IsUnique();
    }
}
