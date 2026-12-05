using Asocia.Core.Ledger;

namespace Asocia.Web.Api.Documents;

// Codigos estables de error de los justificantes. React los traduce; no hay
// frases traducidas en la API.
public static class SupportingDocumentErrorCodes
{
    private const string Prefix = "documents.";

    public const string NotFound = Prefix + "not_found";
    public const string EmptyFile = Prefix + "empty_file";
    public const string TooLarge = Prefix + "too_large";
    public const string UnsupportedType = Prefix + "unsupported_type";
    public const string TargetConflict = Prefix + "target_conflict";
    public const string TargetNotFound = Prefix + "target_not_found";
    public const string FileMissing = Prefix + "file_missing";
    public const string RequestTooLarge = Prefix + "request_too_large";

    public static string For(SupportingDocumentErrorCode code) => code switch
    {
        SupportingDocumentErrorCode.NotFound => NotFound,
        SupportingDocumentErrorCode.EmptyFile => EmptyFile,
        SupportingDocumentErrorCode.TooLarge => TooLarge,
        SupportingDocumentErrorCode.UnsupportedType => UnsupportedType,
        SupportingDocumentErrorCode.TargetConflict => TargetConflict,
        SupportingDocumentErrorCode.TargetNotFound => TargetNotFound,
        _ => NotFound,
    };
}
