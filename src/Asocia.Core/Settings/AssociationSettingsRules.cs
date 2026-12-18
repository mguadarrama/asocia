namespace Asocia.Core.Settings;

// Reglas puras de Ajustes → Asociación (sin base de datos ni disco).
public static class AssociationSettingsRules
{
    // Devuelve el tipo de contenido del logo, o null si no se sube ninguno.
    public static string? ValidateLogo(AssociationLogoUpload? logo)
    {
        if (logo is null)
        {
            return null;
        }

        if (logo.Content.Length == 0 || logo.Content.Length > AssociationLogo.MaxBytes)
        {
            throw new AssociationSettingsException(AssociationSettingsErrorCode.LogoTooBig);
        }

        return AssociationLogo.DetectContentType(logo.FileName, logo.Content)
            ?? throw new AssociationSettingsException(AssociationSettingsErrorCode.LogoInvalidType);
    }
}
