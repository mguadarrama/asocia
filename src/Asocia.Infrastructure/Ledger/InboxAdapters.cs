using Asocia.Core.Ledger;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Ledger;

// IInboxSettings sobre la sección «Inbox» de la configuración.
public sealed class InboxOptionsSettings(IOptions<InboxOptions> options) : IInboxSettings
{
    public bool IsEnabled => options.Value.IsEnabled;

    public string? AllowedSenders => options.Value.AllowedSenders;
}

// IInboxMonitor: el estado en memoria que enseña Ajustes (InboxStatusStore)
// y el log. Solo códigos y tipos de excepción: ni el nombre del fichero ni el
// asunto.
public sealed class InboxMonitor(InboxStatusStore status, ILogger<InboxProcessor> logger) : IInboxMonitor
{
    public void Read(DateTime atUtc) => status.MarkRead(atUtc);

    public void Failed(string errorCode, DateTime atUtc, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        status.MarkError(errorCode, atUtc);
        logger.LogWarning(
            "Buzon de justificantes: fallo {ErrorCode} ({ExceptionType}); se reintenta en la siguiente vuelta.",
            errorCode,
            exception.GetType().Name);
    }

    public void AttachmentIgnored(SupportingDocumentErrorCode code) =>
        logger.LogInformation(
            "Buzon de justificantes: adjunto ignorado ({ErrorCode}).",
            code);

    public void ArchiveFailed(InboxFolder folder, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        logger.LogWarning(
            "Buzon de justificantes: no se pudo archivar el mensaje {Folder} ({ExceptionType}).",
            folder,
            exception.GetType().Name);
    }
}
