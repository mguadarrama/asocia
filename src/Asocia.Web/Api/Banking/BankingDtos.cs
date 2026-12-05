using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;
using Asocia.Core.Banking.Reconciliation;

namespace Asocia.Web.Api.Banking;

// Contrato de /api/v1/bank-accounts, /api/v1/bank-statements,
// /api/v1/bank-movements y /api/v1/reconciliation. Son DTOs de la API,
// nunca entidades de EF: si el modelo cambia, el contrato se toca aquí a
// propósito. Las fechas viajan como "yyyy-MM-dd" (DateOnly) y el dinero como
// número JSON, sin textos formateados.

// --- Cuentas bancarias ----------------------------------------------------

// En las listas el IBAN va enmascarado, igual que en la página de cuentas.
public sealed record BankAccountSummaryResponse(int Id, string DisplayName, string MaskedIban);

public sealed record BankAccountListResponse(
    IReadOnlyList<BankAccountSummaryResponse> Items);

// La ficha sí lleva el IBAN completo, como Account.cshtml.
public sealed record BankAccountDetailsResponse(
    int Id,
    string DisplayName,
    string Iban,
    string ParserKey,
    DateTime CreatedAtUtc);

public sealed record BankAccountRenameRequest(string? DisplayName);

// --- Extractos ------------------------------------------------------------

// Solo los dos finales de una importación correcta: los errores de formato,
// de cuenta o de rango salen como ProblemDetails con su código.
public enum BankStatementImportStatus
{
    Imported,
    AlreadyImported,
}

public sealed record BankStatementImportRowResponse(
    DateTime ImportedAtUtc,
    string FileName,
    string? ImportedBy,
    string Account,
    int TotalRows,
    int NewRows,
    int DuplicateRows,
    int SkippedBeforeDate,
    int SkippedAfterDate);

public sealed record BankStatementImportListResponse(
    IReadOnlyList<BankStatementImportRowResponse> Items);

public sealed record BankStatementImportResponse(
    BankStatementImportStatus Outcome,
    BankAccountSummaryResponse? Account,
    DateTime? ImportedAtUtc,
    int NewRows,
    int DuplicateRows,
    int SkippedBeforeDate,
    int SkippedAfterDate,
    DateOnly? FirstBookingDate,
    DateOnly? LastBookingDate,
    int? BalanceWarningRow);

// --- Movimientos ----------------------------------------------------------

public enum BankMovementKind
{
    All,
    Income,
    Expense,
}

// La cobertura («marzo y abril 2027») se compone en el cliente con Concepts:
// el servidor no manda textos formateados ni traducidos.
public sealed record BankMovementResponse(
    int Id,
    DateOnly BookingDate,
    DateOnly ValueDate,
    string Movement,
    string Details,
    decimal Amount,
    decimal? Balance,
    BankTransactionStatus Status,
    int? MemberId,
    string? MemberAlias,
    string? MemberName,
    IReadOnlyList<string> Concepts,
    int? CategoryId,
    string? CategoryName,
    int SupportingDocumentCount);

public sealed record BankMovementListResponse(
    IReadOnlyList<BankAccountSummaryResponse> Accounts,
    int? AccountId,
    BankMovementKind Kind,
    BankTransactionStatus? Status,
    string? Search,
    IReadOnlyList<BankMovementResponse> Rows,
    int PageNumber,
    int PageCount,
    int PageSize,
    int TotalCount,
    decimal TotalIncomes,
    decimal TotalExpenses,
    decimal TotalBalance);

// --- Revisar ingresos -----------------------------------------------------

public sealed record ReconcileDebtOptionResponse(int ChargeId, string Concept, decimal Pending);

public sealed record ReconcileMonthChoiceResponse(
    DateOnly PeriodStart,
    int? ChargeId,
    decimal Amount,
    decimal Pending,
    bool Exists,
    bool Suggested,
    bool IsPaid);

public sealed record ReconcileSuggestionResponse(
    int MemberId,
    string MemberName,
    int MemberNumber,
    string? MemberAlias,
    IReadOnlyList<int> FeeChargeIds,
    double Score,
    IReadOnlyList<MatchReason> Reasons,
    SuggestionConfidence Confidence,
    IReadOnlyList<ReconcileDebtOptionResponse> Charges,
    bool HasMonthlyFee,
    IReadOnlyList<ReconcileMonthChoiceResponse> MonthChoices,
    IReadOnlyList<DateOnly> CoveredMonths,
    IReadOnlyList<ReconcileDebtOptionResponse> ExtraCharges,
    DateOnly? SuggestedMonth);

public sealed record BankMovementSummaryResponse(
    int Id,
    DateOnly BookingDate,
    string Movement,
    string Details,
    decimal Amount);

public sealed record ReconcileRowResponse(
    BankMovementSummaryResponse Transaction,
    IReadOnlyList<ReconcileSuggestionResponse> Suggestions,
    bool Ambiguous);

public sealed record ReconcileListResponse(
    IReadOnlyList<BankAccountSummaryResponse> Accounts,
    int? AccountId,
    IReadOnlyList<ReconcileRowResponse> Rows,
    int TotalPending,
    int PageNumber,
    int PageCount,
    int PageSize,
    int ConfirmableCount);

public sealed record ReconcileMemberOptionResponse(
    int MemberId,
    string MemberName,
    int MemberNumber,
    bool HasMonthlyFee,
    DateOnly? SuggestedMonth,
    IReadOnlyList<ReconcileMonthChoiceResponse> MonthChoices,
    IReadOnlyList<ReconcileDebtOptionResponse> ExtraCharges,
    string? MemberAlias);

public sealed record ReconcileMemberSearchResponse(
    int TransactionId,
    bool TransactionOnPage,
    IReadOnlyList<ReconcileMemberOptionResponse> Members);

// La confirmación de un ingreso: el mes elegido (null = el sugerido), las
// deudas extra marcadas y si se acepta el pago de más. El reparto entre
// cuotas y la transacción única los hace el servicio.
public sealed record ReconcileConfirmRequest(
    int? MemberId,
    IReadOnlyList<int>? ChargeIds,
    DateOnly? ChosenMonth,
    IReadOnlyList<int>? ExtraChargeIds,
    bool LearnAlias,
    bool AllowOverpayment);

// La confirmación masiva actúa sobre la cuenta indicada, como el formulario
// de la página.
public sealed record ReconcileBulkConfirmRequest(int? AccountId);

public sealed record ReconcileBulkConfirmResponse(int Confirmed, int Skipped);

public sealed record ReconcileDoneResponse(
    int TransactionId,
    BankTransactionStatus Status,
    string? MemberName,
    IReadOnlyList<string> Concepts);

// Cuerpo multipart de la importacion. El endpoint lo lee a mano (para cortar
// el tamaño antes de leerlo); esta clase existe solo para que OpenAPI y el
// cliente generado describan el formulario.
public sealed class BankStatementImportRequest
{
    public IFormFile File { get; set; } = null!;

    public int? AccountId { get; set; }

    public string? FromDate { get; set; }

    public string? ToDate { get; set; }
}
