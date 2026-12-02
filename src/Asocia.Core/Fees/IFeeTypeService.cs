namespace Asocia.Core.Fees;

// Lecturas de la lista de tipos de cuota.
public sealed record FeeTypeSummary
{
    public int Id { get; init; }

    public string Name { get; init; } = "";

    public FeeKind Kind { get; init; }

    public FeePeriod Period { get; init; }

    public decimal DefaultAmount { get; init; }

    public bool IsActive { get; init; }
}

// Todo lo que ensena la lista de tipos: los tipos y cuantos socios activos
// todavia no tienen cuota mensual (para el boton de asignacion masiva).
public sealed record FeeTypeList(
    IReadOnlyList<FeeTypeSummary> Items,
    int ActiveMembersWithoutFee);

// Valores de un tipo para el formulario de edicion.
public sealed record FeeTypeValues(
    int Id,
    string Name,
    FeeKind Kind,
    FeePeriod Period,
    decimal DefaultAmount,
    string? Description,
    int DueDay,
    int EarlyPaymentDays);

// Resultado de asignar un tipo mensual a los socios activos sin cuota.
public sealed record FeeTypeAssignResult(int Assigned, string FeeTypeName);

// Lecturas y acciones de los tipos de cuota. Las reglas viven aqui para que
// la pagina Razor (y la futura API) solo recojan la entrada y traduzcan los
// codigos de FeeValidationException.
public interface IFeeTypeService
{
    // Lista ordenada por nombre, solo activos o todos.
    Task<FeeTypeList> ListAsync(bool showAll, CancellationToken ct = default);

    // Un tipo para editar. Null si no existe.
    Task<FeeTypeValues?> GetAsync(int feeTypeId, CancellationToken ct = default);

    // Alta con las reglas del formulario. Lanza FeeValidationException con
    // los codigos de FeeRuleCode.
    Task<FeeTypeSummary> CreateAsync(
        FeeTypeCommand command, CancellationToken ct = default);

    // Edicion. KeyNotFoundException si el tipo no existe.
    Task<FeeTypeSummary> UpdateAsync(
        int feeTypeId, FeeTypeCommand command, CancellationToken ct = default);

    // Activa o desactiva. Si no existe, no hace nada (como la pagina).
    Task ToggleActiveAsync(int feeTypeId, CancellationToken ct = default);

    // Borra un tipo sin cuotas. Con cuotas lanza FeeValidationException
    // (TypeHasCharges): se desactiva en su lugar.
    Task DeleteAsync(int feeTypeId, CancellationToken ct = default);

    // Asigna este tipo mensual a todos los socios activos sin cuota y genera
    // sus meses. Solo vale para un tipo periodico mensual y activo.
    Task<FeeTypeAssignResult> AssignToActiveMembersAsync(
        int feeTypeId, CancellationToken ct = default);
}
