namespace Asocia.Infrastructure.Email;

// Opciones de la seccion "Email" de la configuracion. Se rellenan con
// variables de entorno. Nada depende de un proveedor concreto.
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public SmtpOptions Smtp { get; set; } = new();

    public string? FromAddress { get; set; }

    public string? FromName { get; set; }

    public string? ReplyTo { get; set; }

    // Maximo de emails por dia natural (en la zona horaria de la
    // asociacion). 0 = sin limite.
    public int DailyLimit { get; set; } = 300;

    public int MaxAttempts { get; set; } = 5;

    public int PollSeconds { get; set; } = 15;
}

public sealed class SmtpOptions
{
    public string? Host { get; set; }

    public int Port { get; set; } = 587;

    // "StartTls" | "SslOnConnect" | "None".
    public string Security { get; set; } = "StartTls";

    public string? User { get; set; }

    public string? Password { get; set; }
}
