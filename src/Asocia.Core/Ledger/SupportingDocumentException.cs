namespace Asocia.Core.Ledger;

// Error de negocio de los justificantes: el mensaje es para el log, no para
// la persona. La pantalla traduce Code.
public sealed class SupportingDocumentException : Exception
{
    public SupportingDocumentException(SupportingDocumentErrorCode code, string message)
        : base(message)
    {
        Code = code;
    }

    public SupportingDocumentErrorCode Code { get; }
}
