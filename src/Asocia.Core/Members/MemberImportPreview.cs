namespace Asocia.Core.Members;

// Vista previa de una importacion: filas validas listas para confirmar y
// filas con errores (numero de linea, valores y reglas incumplidas).
// Las filas con errores se descartan al confirmar.
public sealed record MemberImportPreview(
    IReadOnlyList<MemberImportRow> ValidRows,
    IReadOnlyList<MemberImportRowError> ErrorRows);

public sealed record MemberImportRowError(
    int LineNumber,
    string[] Values,
    IReadOnlyList<MemberRuleViolation> Violations);
