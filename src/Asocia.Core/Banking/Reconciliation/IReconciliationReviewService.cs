using Asocia.Core.Banking.Matching;

namespace Asocia.Core.Banking.Reconciliation;

// Reglas de la pantalla Revisar ingresos que también usa el servicio (y usará
// la API): el umbral fijo para confirmar de golpe y el tamaño de página.
public static class ReconcileRules
{
    // Umbral fijo: la puntuación mínima ya no se edita en la pantalla.
    public const double DefaultMinScore = 0.9;

    // Revisar ingresos muestra 25 movimientos por página (más antiguos
    // primero). La confirmación masiva actúa sobre todos los pendientes.
    public const int PageSize = 25;
}

// Etiqueta de seguridad de una sugerencia, sin números en la vista: a partir
// del umbral fijo es High (es lo que confirmaría de golpe), por encima del
// umbral de nombre de MatchingWeights es Medium y si no Low. La página lo
// traduce con Reconcile_Confidence_<valor>.
public enum SuggestionConfidence
{
    Low,
    Medium,
    High,
}

// Lo mínimo de un movimiento que necesita la pantalla de revisar ingresos.
public sealed record BankMovementSummary(
    int Id,
    DateOnly BookingDate,
    string Movement,
    string Details,
    decimal Amount);

// Una deuda que se puede cobrar con el movimiento.
public sealed record ReconcileDebtOption(int ChargeId, string Concept, decimal Pending);

// Un mes del desplegable «Mes»: igual que MonthOption de cuotas, más si es el
// sugerido y si ya está pagado (se enseña deshabilitado).
public sealed record ReconcileMonthChoice(
    DateOnly PeriodStart,
    int? ChargeId,
    decimal Amount,
    decimal Pending,
    bool Exists,
    bool Suggested,
    bool IsPaid = false);

// Una propuesta del emparejador ya preparada para mostrar: el socio, su
// puntuación y los meses o deudas que cubriría. Con cuota mensual trae el mes
// propuesto (calculado en memoria, sin escribir: el cargo se crea al
// confirmar) y el desplegable de meses.
public sealed record ReconcileSuggestion(
    int MemberId,
    string MemberName,
    int MemberNumber,
    string? MemberAlias,
    IReadOnlyList<int> FeeChargeIds,
    double Score,
    IReadOnlyList<MatchReason> Reasons,
    SuggestionConfidence Confidence,
    IReadOnlyList<ReconcileDebtOption> Charges,
    bool HasMonthlyFee,
    IReadOnlyList<ReconcileMonthChoice> MonthChoices,
    IReadOnlyList<DateOnly> CoveredMonths,
    IReadOnlyList<ReconcileDebtOption> ExtraCharges,
    DateOnly? SuggestedMonth = null);

// Un ingreso pendiente con sus sugerencias. Ambiguous marca que la mejor no es
// decisiva (ni la confirmación masiva la aceptaría).
public sealed record ReconcileRow(
    BankMovementSummary Transaction,
    IReadOnlyList<ReconcileSuggestion> Suggestions,
    bool Ambiguous);

// Todo lo que enseña la página de revisar ingresos: cuentas, filas de la
// página, total de pendientes de la cuenta, página actual y cuántos se
// confirmarían de golpe.
public sealed record ReconcileList(
    IReadOnlyList<BankAccountSummary> Accounts,
    int? AccountId,
    IReadOnlyList<ReconcileRow> Rows,
    int TotalPending,
    int PageNumber,
    int PageCount,
    int ConfirmableCount);

// Un socio del buscador «Otro socio», con sus meses o deudas.
public sealed record ReconcileMemberOption(
    int MemberId,
    string MemberName,
    int MemberNumber,
    bool HasMonthlyFee,
    DateOnly? SuggestedMonth,
    IReadOnlyList<ReconcileMonthChoice> MonthChoices,
    IReadOnlyList<ReconcileDebtOption> ExtraCharges,
    string? MemberAlias = null);

// Resultado del buscador manual: la página ya cargada (para el render
// completo sin JavaScript), el movimiento que se está asignando y los socios
// que coinciden. La búsqueda se hace con la misma foto mensual que LoadAsync,
// en una sola pasada.
public sealed record MemberSearchResult(
    ReconcileList Page,
    int TransactionId,
    bool TransactionOnPage,
    IReadOnlyList<ReconcileMemberOption> Members);

// Confirmación de un ingreso. ChosenMonth es el mes elegido en el desplegable
// (null = el que proponga el servicio) y ExtraChargeIds las deudas extra
// marcadas para un socio con cuota mensual. ReviewerMemberId es quien actúa.
public sealed record ReconcileConfirmCommand(
    int TransactionId,
    int MemberId,
    IReadOnlyList<int> ChargeIds,
    DateOnly? ChosenMonth,
    IReadOnlyList<int> ExtraChargeIds,
    bool LearnAlias,
    bool AllowOverpayment,
    int ReviewerMemberId);

// Estado final de un movimiento ya revisado, para el parcial «hecho».
public sealed record ReconcileDone(
    BankTransactionStatus Status,
    string? MemberName,
    IReadOnlyList<string> Concepts);

// Lecturas y acciones de Revisar ingresos. Las reglas de meses viven aquí
// (con RecurringFeePlanner) y la confirmación resuelve los cargos y llama a
// IPaymentReconciliationService en la misma transacción que hacía la página.
public interface IReconciliationReviewService
{
    // Carga la página. Única escritura: EnsureChargesAsync, una vez por
    // petición (la necesitan los meses que aún no existen). Null si no hay
    // ninguna cuenta.
    Task<ReconcileList?> LoadAsync(
        int? accountId, int page, CancellationToken ct = default);

    // Busca socios para asignar a mano el movimiento indicado, con la misma
    // foto mensual que LoadAsync: devuelve la página cargada y los socios que
    // coinciden. Null si no hay ninguna cuenta.
    Task<MemberSearchResult?> SearchMembersAsync(
        int? accountId, int page, int transactionId, string? query, CancellationToken ct = default);

    // Reparte el ingreso entre los cargos del socio (con el mes elegido o el
    // sugerido) y confirma el pago, todo en una transacción. Los errores son
    // ReconciliationException, FeeOverpaymentException o
    // FeeChargeOutsideMembershipException, como antes.
    Task ConfirmAsync(ReconcileConfirmCommand command, CancellationToken ct = default);

    // Estado final de un movimiento (para el parcial de la fila): socio y
    // conceptos de sus pagos. Null si el movimiento no existe.
    Task<ReconcileDone?> GetDoneAsync(int transactionId, CancellationToken ct = default);
}
