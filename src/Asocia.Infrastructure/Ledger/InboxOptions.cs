namespace Asocia.Infrastructure.Ledger;

// Configuracion del buzon de justificantes (seccion "Inbox"). Se rellena con
// variables de entorno (Inbox__Imap__Host...). Sin Host el buzon esta apagado
// y el servicio en segundo plano no se conecta a ningun sitio.
public sealed class InboxOptions
{
    public const string SectionName = "Inbox";

    public ImapOptions Imap { get; set; } = new();

    // Remitentes extra autorizados, separados por comas. Ademas de estos se
    // aceptan los emails de socios con rol Tesorero o Admin.
    public string? AllowedSenders { get; set; }

    public bool IsEnabled => !string.IsNullOrWhiteSpace(Imap.Host);
}

public sealed class ImapOptions
{
    public string? Host { get; set; }

    public int Port { get; set; } = 993;

    // "SslOnConnect" | "StartTls" | "None".
    public string Security { get; set; } = "SslOnConnect";

    public string? User { get; set; }

    public string? Password { get; set; }

    public string Folder { get; set; } = "INBOX";

    public int PollSeconds { get; set; } = 300;
}
