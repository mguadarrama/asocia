using Asocia.Core.Ledger;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Asocia.Infrastructure.Ledger;

// Lectura del buzon dedicado con MailKit. Lee los mensajes NO leidos de la
// carpeta configurada y guarda en memoria sus adjuntos (como mucho el limite
// de un justificante mas un byte, para que el servicio lo rechace por
// tamano). Al archivar, mueve el mensaje a Asocia/Procesados o
// Asocia/Rechazados; si el servidor no deja crear carpetas o mover, lo
// marca como leido para no procesarlo dos veces.
public sealed class MailKitInboxClient(
    IOptions<InboxOptions> options,
    IOptions<SupportingDocumentOptions> documentOptions) : IInboxClient
{
    private long MaxAttachmentBytes =>
        Math.Max(1, documentOptions.Value.MaxBytes);

    public async Task<IInboxSession> ConnectAsync(CancellationToken ct = default)
    {
        var imap = options.Value.Imap;
        var host = imap.Host;
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new InvalidOperationException("Falta Inbox:Imap:Host en la configuracion.");
        }

        var client = new ImapClient();
        try
        {
            await client.ConnectAsync(host, imap.Port, ParseSecurity(imap.Security), ct);
            if (!string.IsNullOrWhiteSpace(imap.User))
            {
                await client.AuthenticateAsync(imap.User, imap.Password ?? "", ct);
            }

            var folderName = string.IsNullOrWhiteSpace(imap.Folder) ? "INBOX" : imap.Folder;
            var folder = await client.GetFolderAsync(folderName, ct);
            await folder.OpenAsync(FolderAccess.ReadWrite, ct);

            return new MailKitInboxSession(client, folder, MaxAttachmentBytes);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await DisconnectQuietlyAsync(client);
            throw;
        }
        catch (Exception ex)
        {
            await DisconnectQuietlyAsync(client);
            throw Wrap(ex);
        }
    }

    private static async Task DisconnectQuietlyAsync(ImapClient client)
    {
        try
        {
            if (client.IsConnected)
            {
                await client.DisconnectAsync(true, CancellationToken.None);
            }
        }
        catch (Exception)
        {
            // La conexion ya estaba rota: el error original es el que
            // importa.
        }
        finally
        {
            client.Dispose();
        }
    }

    private static InboxClientException Wrap(Exception ex) => ex switch
    {
        MailKit.Security.AuthenticationException =>
            new InboxClientException(InboxErrorCodes.AuthenticationFailed, ex),
        ServiceNotConnectedException or ImapProtocolException
            or IOException or System.Net.Sockets.SocketException =>
            new InboxClientException(InboxErrorCodes.ConnectionFailed, ex),
        _ => new InboxClientException(InboxErrorCodes.ReadFailed, ex),
    };

    private static SecureSocketOptions ParseSecurity(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "none" => SecureSocketOptions.None,
            "starttls" => SecureSocketOptions.StartTls,
            _ => SecureSocketOptions.SslOnConnect,
        };

    private sealed class MailKitInboxSession(
        ImapClient client, IMailFolder inbox, long maxAttachmentBytes) : IInboxSession
    {
        public async Task<IReadOnlyList<InboxMessage>> FetchUnreadAsync(
            CancellationToken ct = default)
        {
            try
            {
                var uids = await inbox.SearchAsync(SearchQuery.NotSeen, ct);
                var messages = new List<InboxMessage>(uids.Count);

                foreach (var uid in uids)
                {
                    ct.ThrowIfCancellationRequested();

                    var mime = await inbox.GetMessageAsync(uid, ct);
                    var attachments = await ReadAttachmentsAsync(mime, maxAttachmentBytes, ct);
                    var from = mime.From.Mailboxes.FirstOrDefault()?.Address ?? "";

                    messages.Add(new InboxMessage(
                        uid.Id,
                        from,
                        mime.Subject,
                        mime.Date.UtcDateTime,
                        attachments));
                }

                return messages;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw Wrap(ex);
            }
        }

        public async Task ArchiveAsync(
            InboxMessage message, InboxFolder folder, CancellationToken ct = default)
        {
            var uid = new UniqueId(message.Uid);
            try
            {
                var target = await EnsureFolderAsync(
                    folder == InboxFolder.Processed ? "Procesados" : "Rechazados", ct);
                await inbox.MoveToAsync(uid, target, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Sin carpetas o sin MOVE, basta con marcarlo como leido.
                try
                {
                    await inbox.AddFlagsAsync(uid, MessageFlags.Seen, true, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception fallback)
                {
                    throw Wrap(fallback);
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                if (client.IsConnected)
                {
                    await client.DisconnectAsync(true, CancellationToken.None);
                }
            }
            finally
            {
                client.Dispose();
            }
        }

        private async Task<IMailFolder> EnsureFolderAsync(
            string name, CancellationToken ct)
        {
            var root = client.GetFolder(client.PersonalNamespaces[0]);
            var asocia = await GetOrCreateAsync(root, "Asocia", ct);
            return await GetOrCreateAsync(asocia, name, ct);
        }

        private static async Task<IMailFolder> GetOrCreateAsync(
            IMailFolder parent, string name, CancellationToken ct)
        {
            try
            {
                return await parent.GetSubfolderAsync(name, ct);
            }
            catch (FolderNotFoundException)
            {
                return await parent.CreateAsync(name, true, ct)
                    ?? throw Wrap(new InvalidOperationException(
                        "El servidor IMAP no devolvio la carpeta creada."));
            }
        }

        // Solo se leen los adjuntos de verdad (Content-Disposition:
        // attachment): las imagenes incrustadas de la firma no son
        // justificantes. Se corta al llegar al limite + 1 byte; el servicio
        // de justificantes lo rechaza por tamano sin guardar nada.
        private static async Task<List<InboxAttachment>> ReadAttachmentsAsync(
            MimeMessage mime, long maxAttachmentBytes, CancellationToken ct)
        {
            var attachments = new List<InboxAttachment>();
            var limit = maxAttachmentBytes + 1;

            foreach (var part in mime.BodyParts.OfType<MimePart>())
            {
                if (!part.IsAttachment)
                {
                    continue;
                }

                var fileName = Path.GetFileName(
                    (part.FileName ?? part.ContentType.Name ?? "adjunto").Trim());
                if (fileName.Length == 0)
                {
                    fileName = "adjunto";
                }

                if (part.Content is null)
                {
                    continue;
                }

                await using var content = part.Content.Open();
                using var buffer = new MemoryStream();
                var chunk = new byte[81920];
                while (buffer.Length < limit)
                {
                    var remaining = (int)Math.Min(chunk.Length, limit - buffer.Length);
                    var read = await content.ReadAsync(chunk.AsMemory(0, remaining), ct);
                    if (read <= 0)
                    {
                        break;
                    }

                    buffer.Write(chunk, 0, read);
                }

                attachments.Add(new InboxAttachment(fileName, buffer.ToArray()));
            }

            return attachments;
        }
    }
}
