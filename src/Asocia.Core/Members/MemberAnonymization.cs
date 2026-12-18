namespace Asocia.Core.Members;

// Valores visibles del registro anonimizado. No son textos de interfaz:
// son los datos que quedan en la ficha y en la contabilidad.
public static class MemberAnonymization
{
    public const string AnonymizedFirstName = "Exsocio";

    // Un socio anonimizado siempre conserva su número; el caso sin número
    // (cuenta técnica) no llega aquí, pero el texto no puede romperse.
    public static string AnonymizedLastName(int? memberNumber) =>
        memberNumber is { } number ? $"nº {number}" : "sin número";

    // Dirección no enrutable (.invalid, RFC 2606) y única por socio. El
    // email sigue siendo obligatorio y único en la base de datos, pero ya
    // no sirve para entrar: el socio está de baja y el enlace mágico solo
    // se emite para socios activos.
    public static string AnonymousEmail(int memberId) => $"anon-{memberId}@anonimizado.invalid";
}
