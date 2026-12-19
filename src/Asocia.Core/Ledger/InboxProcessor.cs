namespace Asocia.Core.Ledger;

// Caso de uso de una vuelta del buzón de justificantes: lee los mensajes no
// leídos (IInboxClient), comprueba el remitente y guarda los adjuntos como
// justificantes pendientes con ISupportingDocumentService (mismas
// comprobaciones de tipo, firma y tamaño). Después archiva el mensaje para no
// volver a procesarlo. Los fallos se anotan con un código (IInboxMonitor) y
// se reintentan en la siguiente vuelta: nunca tumban la app. El IMAP, el
// estado en memoria y el log son adaptadores de Infrastructure.
public sealed class InboxProcessor(
    ISupportingDocumentService documents,
    IInboxClient client,
    IInboxSenderDirectory senders,
    IInboxSettings settings,
    IInboxMonitor monitor,
    TimeProvider time)
{
    public async Task<InboxPollResult> ProcessOnceAsync(CancellationToken ct = default)
    {
        if (!settings.IsEnabled)
        {
            return InboxPollResult.Disabled;
        }

        try
        {
            // El remitente tiene que ser el email de un socio activo con rol
            // Tesorero o Admin, o estar en la lista Inbox:AllowedSenders.
            var members = await senders.ListActiveMembersWithAnyRoleAsync(LedgerRules.InboxSenderRoles, ct);
            var authorized = LedgerRules.AuthorizedInboxSenders(members, settings.AllowedSenders);

            await using var session = await client.ConnectAsync(ct);
            var messages = await session.FetchUnreadAsync(ct);

            var saved = 0;
            var rejected = 0;

            foreach (var message in messages)
            {
                ct.ThrowIfCancellationRequested();

                if (!authorized.TryGetValue(LedgerRules.NormalizeInboxAddress(message.FromAddress), out var memberId))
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

            monitor.Read(time.GetUtcNow().UtcDateTime);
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
            monitor.Failed(code, time.GetUtcNow().UtcDateTime, ex);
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
                    SenderEmail: LedgerRules.NormalizeInboxAddress(message.FromAddress)),
                ct);
            return true;
        }
        catch (SupportingDocumentException ex) when (LedgerRules.IsIgnorableInboxAttachment(ex.Code))
        {
            // Un adjunto que no es un justificante valido se ignora, pero el
            // resto del mensaje se sigue procesando.
            monitor.AttachmentIgnored(ex.Code);
            return false;
        }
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
            monitor.ArchiveFailed(folder, ex);
        }
    }
}
