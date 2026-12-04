namespace Asocia.Core.Settings;

// Tipo de entidad que usa la instalacion. El mismo producto sirve a las dos:
// una cooperativa activa los modulos que solo tienen sentido en ella (por
// ejemplo, el capital social de cada socio). Una asociacion no los ve.
public enum EntityKind
{
    Association,
    Cooperative,
}
