namespace Asocia.Core.Audit;

// Codigos de las acciones del registro. Son estables y se traducen en el
// cliente; el servidor nunca guarda la frase que ve la persona.
public static class AuditActions
{
    public const string MembersExport = "members.export";

    public const string MembersAnonymize = "members.anonymize";

    public const string MembersChangeEmail = "members.change_email";

    // Cualquier escritura hecha por quien tiene el rol Admin. La ruta y el
    // metodo van en TargetType y Details.
    public const string AdminAction = "admin.action";
}
