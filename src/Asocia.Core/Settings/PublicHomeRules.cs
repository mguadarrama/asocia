namespace Asocia.Core.Settings;

// Límites de la portada pública. Los comparten el servicio, la validación de
// la API y la configuración de EF para que no se separen.
public static class PublicHomeRules
{
    public const int PresentationMaxLength = 4000;

    public const int PhoneMaxLength = 50;

    public const int AddressMaxLength = 300;
}
