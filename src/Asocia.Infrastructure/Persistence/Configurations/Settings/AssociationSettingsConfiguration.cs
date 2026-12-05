using Asocia.Core.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Asocia.Infrastructure.Persistence.Configurations.Settings;

public sealed class AssociationSettingsConfiguration : IEntityTypeConfiguration<AssociationSettings>
{
    public void Configure(EntityTypeBuilder<AssociationSettings> builder)
    {
        builder.Property(e => e.Name).HasMaxLength(200).IsRequired();
        builder.Property(e => e.ShortName).HasMaxLength(50);
        builder.Property(e => e.TaxId).HasMaxLength(20);
        builder.Property(e => e.ContactEmail).HasMaxLength(200);
        builder.Property(e => e.LogoFileName).HasMaxLength(200);
        builder.Property(e => e.DefaultCulture).HasMaxLength(5).IsRequired();
        // Una asociacion por defecto: las instalaciones que ya existen se
        // quedan como estaban al migrar.
        builder.Property(e => e.EntityKind)
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(EntityKind.Association)
            .IsRequired();
        builder.Property(e => e.TimeZoneId).HasMaxLength(64).IsRequired();
        builder.Property(e => e.PrivacyNotice).HasMaxLength(20000);

        // La portada pública nace encendida: las instalaciones que ya
        // existían también la ven al migrar. Se apaga desde Ajustes.
        builder.Property(e => e.PublicHomeEnabled).HasDefaultValue(true).IsRequired();
        builder.Property(e => e.PublicPresentationEs)
            .HasMaxLength(PublicHomeRules.PresentationMaxLength);
        builder.Property(e => e.PublicPresentationCa)
            .HasMaxLength(PublicHomeRules.PresentationMaxLength);
        builder.Property(e => e.PublicPhone).HasMaxLength(PublicHomeRules.PhoneMaxLength);
        builder.Property(e => e.PublicAddress).HasMaxLength(PublicHomeRules.AddressMaxLength);
    }
}
