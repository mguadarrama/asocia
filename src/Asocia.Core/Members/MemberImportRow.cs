namespace Asocia.Core.Members;

// Una fila valida lista para importar (ya convertida y normalizada).
public sealed record MemberImportRow(
    int LineNumber,
    int MemberNumber,
    string FirstName,
    string LastName,
    string? Email,
    string? Phone,
    string? NationalId,
    DateOnly? BirthDate,
    string? Address,
    DateOnly JoinedOn,
    string? CoHolderName = null,
    string? Alias = null,
    string? Notes = null);
