using Asocia.Core.Banking;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Banking;

public sealed class BankAccountConfiguration : IEntityTypeConfiguration<BankAccount>
{
    public void Configure(EntityTypeBuilder<BankAccount> builder)
    {
        builder.Property(e => e.DisplayName).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Iban).HasMaxLength(34).IsRequired();
        builder.Property(e => e.ParserKey).HasMaxLength(30).IsRequired();
        builder.HasIndex(e => e.Iban).IsUnique();
    }
}
