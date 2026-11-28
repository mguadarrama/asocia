namespace Asocia.Core.Email;

public sealed record EmailMessage(string ToAddress, string? ToName, string Subject, string HtmlBody, string TextBody, string Category);
