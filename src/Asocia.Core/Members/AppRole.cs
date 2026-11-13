namespace Asocia.Core.Members;

// Cargos con acceso especial. Ser socio activo con email ya implica
// el rol "socio" y no se guarda.
public enum AppRole
{
    Treasurer,
    Secretary,
    President,
    Admin,
}
