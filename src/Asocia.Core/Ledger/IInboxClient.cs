namespace Asocia.Core.Ledger;

// Mensaje sin leer del buzon de justificantes, ya con los adjuntos en
// memoria. El procesador no habla IMAP: solo ve esto, asi que los tests
// pueden usar un buzon falso sin servidor.
public sealed record InboxMessage(
    uint Uid,
    string FromAddress,
    string? Subject,
    DateTime ReceivedAtUtc,
    IReadOnlyList<InboxAttachment> Attachments);

// Adjunto tal como llega. El tipo real no se fia de nada de lo que diga el
// correo: el servicio de justificantes lo detecta por la firma del fichero.
public sealed record InboxAttachment(string FileName, byte[] Content);

// Carpetas donde se deja cada mensaje despues de procesarlo.
public enum InboxFolder
{
    Processed,
    Rejected,
}

// Una conexion IMAP abierta. El cliente real se conecta al abrir la sesion;
// la sesion lee los no leidos y los archiva. Al liberarla se desconecta.
public interface IInboxSession : IAsyncDisposable
{
    Task<IReadOnlyList<InboxMessage>> FetchUnreadAsync(CancellationToken ct = default);

    // Mueve el mensaje a la carpeta Asocia/<Procesados|Rechazados>. Si no se
    // puede crear la carpeta o el servidor no sabe mover, lo marca como
    // leido para no procesarlo otra vez.
    Task ArchiveAsync(
        InboxMessage message, InboxFolder folder, CancellationToken ct = default);
}

// Cliente IMAP del buzon. Hay una implementacion con MailKit y los tests
// usan una falsa.
public interface IInboxClient
{
    Task<IInboxSession> ConnectAsync(CancellationToken ct = default);
}

// Codigos estables del estado del buzon. La API los devuelve y React los
// traduce: no son frases.
public static class InboxErrorCodes
{
    public const string ConnectionFailed = "connection_failed";
    public const string AuthenticationFailed = "authentication_failed";
    public const string ReadFailed = "read_failed";
    public const string Unknown = "unknown";
}

// Error al hablar con el servidor IMAP, ya clasificado con un codigo
// estable. El mensaje interno no se ensena: puede llevar datos del servidor.
public sealed class InboxClientException(string errorCode, Exception inner)
    : Exception("No se pudo leer el buzon de justificantes.", inner)
{
    public string ErrorCode { get; } = errorCode;
}

// Resultado de una vuelta del buzon.
public sealed record InboxPollResult(
    bool Enabled,
    int Received,
    int Saved,
    int Rejected,
    string? ErrorCode)
{
    public static readonly InboxPollResult Disabled =
        new(false, 0, 0, 0, null);

    public static InboxPollResult Completed(int received, int saved, int rejected) =>
        new(true, received, saved, rejected, null);

    public static InboxPollResult Failed(string errorCode) =>
        new(true, 0, 0, 0, errorCode);
}
