namespace Asocia.Core.Email;

public sealed class OutboxMessage
{
    public int Id { get; set; }

    public string ToAddress { get; set; } = "";

    // Socio al que va dirigido el mensaje, si la dirección es la suya en el
    // momento de encolarlo. Permite borrar sus emails al anonimizarlo aunque
    // después haya cambiado de dirección.
    public int? MemberId { get; set; }

    public string? ToName { get; set; }

    public string Subject { get; set; } = "";

    public string HtmlBody { get; set; } = "";

    public string TextBody { get; set; } = "";

    public EmailPriority Priority { get; set; }

    public OutboxStatus Status { get; set; }

    public int Attempts { get; set; }

    public DateTime NotBeforeUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime? SentAtUtc { get; set; }

    public string? LastError { get; set; }

    public string Category { get; set; } = "";
}
