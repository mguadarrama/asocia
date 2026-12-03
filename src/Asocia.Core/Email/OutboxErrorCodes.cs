namespace Asocia.Core.Email;

// Codigos estables de fallo de envio. Se guardan en OutboxMessage.LastError y
// la API los devuelve tal cual: React los traduce. Nunca llevan el texto del
// servidor SMTP ni direcciones de email, para no filtrar datos del
// destinatario en la cola ni en los logs.
public static class OutboxErrorCodes
{
    // El servidor rechazo el mensaje (destinatario, remitente o contenido).
    public const string Rejected = "smtp.rejected";

    // No se pudo conectar o la conexion tardo demasiado.
    public const string Timeout = "smtp.timeout";

    // El servidor rechazo las credenciales.
    public const string AuthFailed = "smtp.auth_failed";

    // Cualquier otro fallo del transporte.
    public const string Unknown = "smtp.unknown";

    // El cuerpo guardado no se puede descifrar con las claves actuales.
    public const string BodyUnreadable = "email.body_unreadable";
}
