namespace Asocia.Core.Fees;

// Estados del filtro de «Quien debe que». El valor llega del formulario como
// texto (open, pending, partial, paid, overdue, cancelled, all); el servicio
// lo normaliza y devuelve el estado efectivo.
public enum FeeChargeListStatus
{
    Open,
    Pending,
    Partial,
    Paid,
    Overdue,
    Cancelled,
    All,
}

public static class FeeChargeListStatuses
{
    // Texto del formulario -> estado. Cualquier otro valor es «open», que es
    // el filtro por defecto de la lista.
    public static FeeChargeListStatus Parse(string? status) => status switch
    {
        "pending" => FeeChargeListStatus.Pending,
        "partial" => FeeChargeListStatus.Partial,
        "paid" => FeeChargeListStatus.Paid,
        "overdue" => FeeChargeListStatus.Overdue,
        "cancelled" => FeeChargeListStatus.Cancelled,
        "all" => FeeChargeListStatus.All,
        _ => FeeChargeListStatus.Open,
    };

    // Estado -> texto del formulario, para marcar la opcion del desplegable.
    public static string ToWireValue(this FeeChargeListStatus status) => status switch
    {
        FeeChargeListStatus.Pending => "pending",
        FeeChargeListStatus.Partial => "partial",
        FeeChargeListStatus.Paid => "paid",
        FeeChargeListStatus.Overdue => "overdue",
        FeeChargeListStatus.Cancelled => "cancelled",
        FeeChargeListStatus.All => "all",
        _ => "open",
    };
}

// Filtro de la lista y de la exportacion. La lista no pagina (igual que la
// pagina Razor); la exportacion devuelve todo lo filtrado.
public sealed record FeeChargeListQuery(
    string? Status = null,
    int? FeeTypeId = null,
    int? Year = null,
    string? Member = null);

// Un tipo de cuota resumido para los desplegables y la lista de tipos.
public sealed record FeeTypeOption(
    int Id,
    string Name,
    FeeKind Kind,
    FeePeriod Period,
    decimal DefaultAmount);

// Un socio para el desplegable de alta de cuota suelta.
public sealed record FeeMemberOption(int Id, int? MemberNumber, string FullName);

// Un pago ya proyectado, sin entidad de EF.
public sealed record FeePaymentItem(
    int Id,
    decimal Amount,
    DateOnly PaidOn,
    PaymentMethod Method,
    int? BankTransactionId,
    string? Notes);

// Una cuota con sus importes ya calculados para mostrar en las listas. Los
// nombres siguen a los de la entidad para que las vistas Razor solo cambien
// el acceso (row.Charge.Amount pasa a row.Amount).
public sealed record FeeChargeItem
{
    public int Id { get; init; }

    public int MemberId { get; init; }

    public int? MemberNumber { get; init; }

    public string MemberName { get; init; } = "";

    public string FeeTypeName { get; init; } = "";

    public string Concept { get; init; } = "";

    public DateOnly? PeriodStart { get; init; }

    public DateOnly? PeriodEnd { get; init; }

    public decimal Amount { get; init; }

    public DateOnly DueDate { get; init; }

    public DateTime? CancelledAtUtc { get; init; }

    public string? CancelReason { get; init; }

    public decimal Paid { get; init; }

    public decimal Pending { get; init; }

    public FeeChargeStatus Status { get; init; }

    public bool Overdue { get; init; }

    public IReadOnlyList<FeePaymentItem> Payments { get; init; } = [];

    // El recibo de la cuota (el emitido o, si no hay, el último anulado).
    // Null si todavía no se ha emitido ninguno.
    public ReceiptInfo? Receipt { get; init; }
}

// Totales de la lista, sin las cuotas anuladas.
public sealed record FeeChargeTotals(
    int Count,
    decimal Amount,
    decimal Paid,
    decimal Pending);

// Todo lo que necesita «Quien debe que»: el estado normalizado, los tipos
// para el filtro, las filas y los totales.
public sealed record FeeChargeListPage(
    FeeChargeListStatus Status,
    IReadOnlyList<FeeTypeOption> FeeTypes,
    IReadOnlyList<FeeChargeItem> Rows,
    FeeChargeTotals Totals);

// Datos del formulario de cuota suelta: socios activos y tipos que no son
// periodicos.
public sealed record FeeChargeCreateForm(
    IReadOnlyList<FeeMemberOption> Members,
    IReadOnlyList<FeeTypeOption> FeeTypes);

// Datos del formulario de generacion: tipos periodicos, periodos del ano,
// el periodo elegido y la vista previa de cuantas cuotas se crearan.
public sealed record FeeChargeGenerateForm(
    IReadOnlyList<FeeTypeOption> FeeTypes,
    FeeTypeOption? SelectedType,
    IReadOnlyList<FeePeriodRange> PeriodRanges,
    FeePeriodRange? SelectedRange,
    int Year,
    int CurrentYear,
    bool HasPreview,
    int ToCreate,
    int AlreadyExisted);

// Cuotas de un socio y su total pendiente.
public sealed record MemberCharges(
    IReadOnlyList<FeeChargeItem> Rows,
    decimal TotalPending);

// Lecturas de las paginas de cuotas. La API usara las mismas consultas.
public interface IFeeChargeQueryService
{
    // Lista filtrada y ordenada por vencimiento y numero de socio. Incluye
    // los tipos del filtro y los totales sin las anuladas.
    Task<FeeChargeListPage> ListAsync(
        FeeChargeListQuery query, CancellationToken ct = default);

    // Las mismas filas que la lista, sin tipos ni totales, para el CSV.
    Task<IReadOnlyList<FeeChargeItem>> ExportAsync(
        FeeChargeListQuery query, CancellationToken ct = default);

    // Una cuota con su socio, su tipo y sus pagos. Null si no existe.
    Task<FeeChargeItem?> GetChargeAsync(int chargeId, CancellationToken ct = default);

    // Datos del formulario de cuota suelta.
    Task<FeeChargeCreateForm> GetCreateFormAsync(CancellationToken ct = default);

    // Datos del formulario de generacion. periodStart llega como texto
    // (yyyy-MM-dd) tal cual del formulario; null = ningun periodo elegido.
    Task<FeeChargeGenerateForm> GetGenerateFormAsync(
        int? feeTypeId, int? year, string? periodStart, CancellationToken ct = default);

    // Cuotas de un socio, ordenadas por vencimiento.
    Task<MemberCharges> GetByMemberAsync(int memberId, CancellationToken ct = default);

    // Movimiento del banco que genero un pago, para deshacer su conciliacion.
    // Null si el pago no existe o no viene del banco.
    Task<int?> GetPaymentBankTransactionIdAsync(
        int paymentId, CancellationToken ct = default);
}
