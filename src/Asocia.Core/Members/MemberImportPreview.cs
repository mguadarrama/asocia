namespace Asocia.Core.Members;

// Vista previa de una importacion: filas validas listas para confirmar y
// filas con errores (numero de linea, valores y reglas incumplidas).
// Las filas con errores se descartan al confirmar. IgnoredColumns son las
// columnas antiguas que el fichero traía y que ya no se guardan.
public sealed record MemberImportPreview(
    IReadOnlyList<MemberImportRow> ValidRows,
    IReadOnlyList<MemberImportRowError> ErrorRows,
    IReadOnlyList<string> IgnoredColumns);

public sealed record MemberImportRowError(
    int LineNumber,
    string[] Values,
    IReadOnlyList<MemberRuleViolation> Violations);
