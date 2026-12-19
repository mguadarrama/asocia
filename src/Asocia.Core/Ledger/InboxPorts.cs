using Asocia.Core.Members;

namespace Asocia.Core.Ledger;

// Ajustes del buzón que necesita el caso de uso, sin los datos de conexión
// (esos solo los ve el cliente IMAP). Los lee de la configuración
// («Inbox») un adaptador de Infrastructure.
public interface IInboxSettings
{
    // Sin servidor configurado el buzón está apagado.
    bool IsEnabled { get; }

    // Remitentes extra autorizados, separados por comas.
    string? AllowedSenders { get; }
}

// Un socio que puede mandar justificantes por email, tal como lo devuelve
// IInboxSenderDirectory.
public sealed record InboxSenderMember(int MemberId, string? Email);

// Puerto de lectura de los socios que pueden mandar justificantes. Lo
// implementa EfInboxSenderDirectory.
public interface IInboxSenderDirectory
{
    // Socios activos (sin fecha de baja), con email y con alguno de esos
    // roles.
    Task<IReadOnlyList<InboxSenderMember>> ListActiveMembersWithAnyRoleAsync(
        IReadOnlyCollection<AppRole> roles, CancellationToken ct = default);
}

// Puerto de salida de lo que el buzón anota: el estado que enseña Ajustes y
// el log. En el log nunca van ni el nombre del fichero ni el asunto: solo
// códigos y tipos de excepción.
public interface IInboxMonitor
{
    // Vuelta terminada.
    void Read(DateTime atUtc);

    // Vuelta fallida con su código estable; se reintenta en la siguiente.
    void Failed(string errorCode, DateTime atUtc, Exception exception);

    // Adjunto que no es un justificante válido.
    void AttachmentIgnored(SupportingDocumentErrorCode code);

    // Mensaje que no se pudo archivar (sigue sin leer y se reintenta).
    void ArchiveFailed(InboxFolder folder, Exception exception);
}
