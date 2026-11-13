namespace Asocia.Core.Email;

// Boton opcional de un email (por ejemplo, el enlace magico de entrada).
public sealed record EmailButton(string Text, string Url);

// Cuerpo de un email ya compuesto, en HTML y en texto plano.
public sealed record EmailBody(string Html, string Text);

// Compone emails con el layout comun de la asociacion a partir de un
// titulo, unos parrafos y un boton opcional. Quien llama pasa el pie ya
// localizado (EmailText) en el idioma del socio.
public interface IEmailComposer
{
    Task<EmailBody> ComposeAsync(
        string title,
        IReadOnlyList<string> paragraphs,
        EmailButton? button,
        string footer,
        CancellationToken ct = default);
}
