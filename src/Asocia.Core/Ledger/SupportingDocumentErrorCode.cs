namespace Asocia.Core.Ledger;

// Codigos de error de los justificantes. La API los convierte en
// "documents.<codigo_en_snake_case>"; no son textos para la persona.
public enum SupportingDocumentErrorCode
{
    NotFound,
    EmptyFile,
    TooLarge,
    UnsupportedType,
    TargetConflict,
    TargetNotFound,
}
