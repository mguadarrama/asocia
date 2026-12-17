using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Ledger;

// Una vuelta del buzon: lee los mensajes no leidos, comprueba el remitente y
// guarda los adjuntos como justificantes pendientes con el servicio de la
// tarea 256 (mismas comprobaciones de tipo, firma y tamano). Despues archiva
// el mensaje para no volver a procesarlo. Los fallos de conexion se anotan
// con un codigo y se reintentan en la siguiente vuelta: nunca tumban la app.
public sealed class InboxProcessor(
    AsociaDbContext db,
    ISupportingDocumentService documents,
    IInboxClient client,
    IOptions<InboxOptions> options,
    InboxStatusStore status,
    TimeProvider time,
    ILogger<InboxProcessor> logger)
{
    public async Task<InboxPollResult> ProcessOnceAsync(CancellationToken ct = default)
    {
        if (!options.Value.IsEnabled)
        {
            return InboxPollResult.Disabled;
        }

        try
        {
            var authorized = await LoadAuthorizedSendersAsync(ct);
            await using var session = await client.ConnectAsync(ct);
            var messages = await session.FetchUnreadAsync(ct);

            var saved = 0;
            var rejected = 0;

            foreach (var message in messages)
            {
                ct.ThrowIfCancellationRequested();

                if (!authorized.TryGetValue(Normalize(message.FromAddress), out var memberId))
                {
                    rejected++;
                    await ArchiveQuietlyAsync(session, message, InboxFolder.Rejected, ct);
                    continue;
                }

                foreach (var attachment in message.Attachments)
                {
                    if (await TrySaveAttachmentAsync(message, attachment, memberId, ct))
                    {
                        saved++;
                    }
                }

                // Tambien se archiva el mensaje sin adjuntos validos: no hay
                // que volver a leerlo en cada vuelta.
                await ArchiveQuietlyAsync(session, message, InboxFolder.Processed, ct);
            }

            status.MarkRead(time.GetUtcNow().UtcDateTime);
            return InboxPollResult.Completed(messages.Count, saved, rejected);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var code = ex is InboxClientException clientError
                ? clientError.ErrorCode
                : InboxErrorCodes.Unknown;
            status.MarkError(code, time.GetUtcNow().UtcDateTime);
            logger.LogWarning(
                "Buzon de justificantes: fallo {ErrorCode} ({ExceptionType}); se reintenta en la siguiente vuelta.",
                code,
                ex.GetType().Name);
            return InboxPollResult.Failed(code);
        }
    }

    private async Task<bool> TrySaveAttachmentAsync(
        InboxMessage message,
        InboxAttachment attachment,
        int? memberId,
        CancellationToken ct)
    {
        try
        {
            await documents.UploadAsync(
                new SupportingDocumentUpload(
                    attachment.FileName,
                    new MemoryStream(attachment.Content, writable: false),
                    attachment.Content.LongLength,
                    Notes: message.Subject,
                    Date: DateOnly.FromDateTime(message.ReceivedAtUtc),
                    UploadedByMemberId: memberId,
                    Source: SupportingDocumentSource.Email,
                    SenderEmail: Normalize(message.FromAddress)),
                ct);
            return true;
        }
        catch (SupportingDocumentException ex)
            when (ex.Code is SupportingDocumentErrorCode.EmptyFile
                or SupportingDocumentErrorCode.TooLarge
                or SupportingDocumentErrorCode.UnsupportedType)
        {
            // Un adjunto que no es un justificante valido se ignora, pero el
            // resto del mensaje se sigue procesando. En el log solo el
            // codigo: ni el nombre del fichero ni el asunto.
            logger.LogInformation(
                "Buzon de justificantes: adjunto ignorado ({ErrorCode}).",
                ex.Code);
            return false;
        }
    }

    // El remitente tiene que ser el email de un socio activo con rol
    // Tesorero o Admin, o estar en la lista Inbox:AllowedSenders. El correo se puede
    // falsificar: es un limite conocido, documentado en el despliegue.
    private async Task<Dictionary<string, int?>> LoadAuthorizedSendersAsync(
        CancellationToken ct)
    {
        var authorized = new Dictionary<string, int?>(StringComparer.Ordinal);

        var members = await db.Members
            .AsNoTracking()
            .Where(m => m.Email != null
                && m.LeftOn == null
                && m.Roles.Any(role => role.Role == AppRole.Treasurer
                    || role.Role == AppRole.Admin))
            .Select(m => new { m.Id, m.Email })
            .ToListAsync(ct);

        foreach (var member in members)
        {
            var email = Normalize(member.Email);
            if (email.Length > 0)
            {
                authorized.TryAdd(email, member.Id);
            }
        }

        foreach (var extra in (options.Value.AllowedSenders ?? "").Split(','))
        {
            var email = Normalize(extra);
            if (email.Length > 0)
            {
                authorized.TryAdd(email, null);
            }
        }

        return authorized;
    }

    private async Task ArchiveQuietlyAsync(
        IInboxSession session,
        InboxMessage message,
        InboxFolder folder,
        CancellationToken ct)
    {
        try
        {
            await session.ArchiveAsync(message, folder, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Si no se puede archivar, el mensaje sigue sin leer y se
            // reintenta; no se pierde nada.
            logger.LogWarning(
                "Buzon de justificantes: no se pudo archivar el mensaje {Folder} ({ExceptionType}).",
                folder,
                ex.GetType().Name);
        }
    }

    // Misma normalizacion que Member.Email, y admite "Nombre <email>".
    private static string Normalize(string? address)
    {
        var text = (address ?? "").Trim();
        var start = text.LastIndexOf('<');
        var end = text.LastIndexOf('>');
        if (start >= 0 && end > start)
        {
            text = text[(start + 1)..end];
        }

        return MemberCsvParser.NormalizeEmail(text) ?? "";
    }
}
