namespace Asocia.Core.Members;

// Estado del registro que se está mirando en la lista de socios. El valor
// llega del formulario como texto (active, left, all, never, noemail); el
// servicio lo normaliza y devuelve el estado efectivo.
public enum MemberListStatus
{
    Active,
    Left,
    All,
    NeverLoggedIn,
    NoEmail,
}

// Filtro de la lista y de la exportación. La paginación es la de la lista;
// la exportación la ignora y devuelve todo lo filtrado.
public sealed record MemberListQuery(
    string? Search,
    string? Status,
    int Page = 1,
    int PageSize = 50);

// Tipos de cuota mensual que se pueden asignar desde la ficha del socio.
public sealed record MemberFeeTypeOption(int Id, string Name);

// Datos de un socio pensados para mostrar, sin entidad de EF ni seguimiento.
// Los nombres coinciden con los de Member para que las vistas Razor no
// cambien; el servicio los proyecta directamente en la consulta.
public sealed record MemberSummary
{
    public int Id { get; init; }

    public int? MemberNumber { get; init; }

    public string FirstName { get; init; } = "";

    public string LastName { get; init; } = "";

    public string? Email { get; init; }

    public string? Phone { get; init; }

    public string? NationalId { get; init; }

    public string? Alias { get; init; }

    public string? CoHolderName { get; init; }

    public string? Notes { get; init; }

    public DateOnly JoinedOn { get; init; }

    public DateOnly? LeftOn { get; init; }

    public LeaveReason? LeaveReason { get; init; }

    public int? RecurringFeeTypeId { get; init; }

    public string? RecurringFeeTypeName { get; init; }

    public decimal? RecurringFeeAmount { get; init; }

    public decimal? RecurringFeeTypeDefaultAmount { get; init; }

    public DateTime? InvitedAtUtc { get; init; }

    public DateTime? LastLoginAtUtc { get; init; }

    public DateTime? AnonymizedAtUtc { get; init; }

    public bool IsSystemAccount { get; init; }

    public bool IsActive => LeftOn is null;

    public string FullName => $"{FirstName} {LastName}".Trim();

    // Importe efectivo de la cuota mensual: el propio del socio o, si no
    // tiene, el del tipo. Null cuando el socio no tiene cuota mensual.
    public decimal? EffectiveRecurringFeeAmount =>
        RecurringFeeTypeId is null
            ? null
            : RecurringFeeAmount ?? RecurringFeeTypeDefaultAmount;
}

// Columnas que exporta el CSV del registro de socios.
public sealed record MemberExportRow
{
    public int MemberId { get; init; }

    public int? MemberNumber { get; init; }

    public string FirstName { get; init; } = "";

    public string LastName { get; init; } = "";

    public string? Email { get; init; }

    public string? Phone { get; init; }

    public string? NationalId { get; init; }

    public DateOnly JoinedOn { get; init; }

    public DateOnly? LeftOn { get; init; }

    public string? Alias { get; init; }

    public string? CoHolderName { get; init; }

    public string? Notes { get; init; }

    // Saldo de capital social del socio. Null cuando la entidad no es
    // cooperativa: el CSV de socios solo anade la columna cuando tiene valor.
    public decimal? CapitalBalance { get; init; }
}

// Una entrada del historial de la ficha, ya proyectada.
public sealed record MemberHistoryItem(
    MemberHistoryKind Kind,
    DateTime OccurredAtUtc,
    int? ByMemberId,
    string? Details);

// Página de la lista de socios: los elementos y los totales que necesita el
// paginador. Status es el estado ya normalizado.
public sealed record MemberListPage(
    IReadOnlyList<MemberSummary> Items,
    int TotalCount,
    int PageNumber,
    int TotalPages,
    MemberListStatus Status);

// Todo lo que enseña la ficha: el socio, su historial, los nombres de quien
// hizo cada entrada, si tiene cuotas pendientes, si la baja ya superó el
// plazo de conservación, si se puede convertir en cuenta técnica y si la
// ficha tiene algún cargo de la Junta (para el cambio de email).
public sealed record MemberDetails(
    MemberSummary Member,
    IReadOnlyList<MemberHistoryItem> History,
    IReadOnlyDictionary<int, string> HistoryActorNames,
    bool HasPendingCharges,
    bool RetentionElapsed,
    bool CanConvertToSystemAccount,
    bool HasBoardRole,
    string InvitationStatus,
    DateTime? InvitationStatusAtUtc);

// Datos del formulario de alta: el siguiente número libre, la fecha de hoy
// y los tipos de cuota mensual que se pueden asignar.
public sealed record MemberCreateForm(
    int NextMemberNumber,
    DateOnly Today,
    IReadOnlyList<MemberFeeTypeOption> MonthlyFeeTypes);

// Datos del formulario de edición, incluido si quien actúa puede cambiar el
// email (solo un cargo de la Junta cuando la ficha tiene algún cargo).
public sealed record MemberEditForm(
    MemberSummary Member,
    bool CanEditEmail,
    DateOnly Today,
    IReadOnlyList<MemberFeeTypeOption> MonthlyFeeTypes);

// Datos del formulario de baja: el socio, la fecha propuesta y cuántos meses
// posteriores sin pagos se anularán.
public sealed record MemberLeaveForm(
    MemberSummary Member,
    DateOnly DefaultLeftOn,
    int ChargesToCancel);

// Datos del formulario de reingreso. La fecha de hoy es la propuesta.
public sealed record MemberRejoinForm(MemberSummary Member, DateOnly Today);

// Lecturas de las páginas de socios. La API usará las mismas consultas.
public interface IMemberDirectoryService
{
    // Lista filtrada, ordenada con el orden natural de alias y paginada.
    Task<MemberListPage> ListAsync(MemberListQuery query, CancellationToken ct = default);

    // Todo el registro filtrado, ordenado por número de socio, para el CSV.
    Task<IReadOnlyList<MemberExportRow>> ExportAsync(
        MemberListQuery query, CancellationToken ct = default);

    // Ficha completa de un socio real (las cuentas técnicas no tienen ficha
    // en Socios). Null si no existe o es una cuenta técnica.
    Task<MemberDetails?> GetDetailsAsync(int memberId, CancellationToken ct = default);

    // Datos del formulario de alta.
    Task<MemberCreateForm> GetCreateFormAsync(CancellationToken ct = default);

    // Datos del formulario de edición. Null si no existe o es una cuenta
    // técnica.
    Task<MemberEditForm?> GetEditFormAsync(
        int memberId, bool actorIsBoard, CancellationToken ct = default);

    // Datos del formulario de baja. leftOn es la fecha que trae la petición
    // (null = hoy). Null si el socio no existe o es una cuenta técnica.
    Task<MemberLeaveForm?> GetLeaveFormAsync(
        int memberId, DateOnly? leftOn = null, CancellationToken ct = default);

    // Datos del formulario de reingreso. Null si el socio no existe o es una
    // cuenta técnica.
    Task<MemberRejoinForm?> GetRejoinFormAsync(
        int memberId, CancellationToken ct = default);

    // Ficha mínima para las páginas que solo necesitan el nombre y fechas
    // (corregir baja). Null si no existe o es una cuenta técnica.
    Task<MemberSummary?> GetMemberAsync(int memberId, CancellationToken ct = default);
}
