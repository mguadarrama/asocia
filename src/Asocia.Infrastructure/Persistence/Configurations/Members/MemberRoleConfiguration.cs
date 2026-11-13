using Asocia.Core.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Members;

public sealed class MemberRoleConfiguration : IEntityTypeConfiguration<MemberRole>
{
    public void Configure(EntityTypeBuilder<MemberRole> builder)
    {
        builder.HasKey(e => new { e.MemberId, e.Role });
        builder.Property(e => e.Role).HasConversion<string>().IsRequired();
    }
}
