namespace Asocia.Infrastructure.Email;

// Proposito de Data Protection para los cuerpos de la cola de emails.
// Las claves viven en <DataPath>/keys, fuera de app.db y de sus copias.
public static class EmailBodyProtection
{
    public const string Purpose = "Asocia.Email.Body";
}
