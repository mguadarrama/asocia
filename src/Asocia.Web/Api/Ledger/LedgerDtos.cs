using Asocia.Core.Ledger;

namespace Asocia.Web.Api.Ledger;

// Contrato de /api/v1/cash-accounts, /api/v1/cash-entries,
// /api/v1/ledger-categories, /api/v1/category-rules,
// /api/v1/ledger-movements y /api/v1/account-statement. Son DTOs de la API,
// nunca entidades de EF: si el modelo cambia, el contrato se toca aquí a
// propósito. Las fechas viajan como "yyyy-MM-dd" (DateOnly) y el dinero como
// número JSON, sin textos formateados.

// --- Cajas de efectivo ----------------------------------------------------

public sealed record CashAccountResponse(
    int Id,
    string Name,
    decimal OpeningBalance,
    DateOnly OpeningDate,
    bool IsActive);

public sealed record CashAccountRowResponse(
    int Id,
    string Name,
    decimal OpeningBalance,
    DateOnly OpeningDate,
    bool IsActive,
    decimal Balance);

public sealed record CashAccountListResponse(
    IReadOnlyList<CashAccountRowResponse> Items);

// Alta y edición. Los campos son nulables para poder distinguir «falta» de un
// valor por defecto; la forma la valida LedgerValidation antes de llamar al
// servicio.
public sealed record CashAccountRequest(
    string? Name,
    decimal? OpeningBalance,
    DateOnly? OpeningDate,
    bool? IsActive);

// --- Categorías del libro -------------------------------------------------

public sealed record LedgerCategoryResponse(
    int Id,
    string Name,
    LedgerCategoryKind Kind,
    int SortOrder,
    bool IsActive);

public sealed record LedgerCategoryListResponse(
    IReadOnlyList<LedgerCategoryResponse> Items);

public sealed record LedgerCategoryCreateRequest(
    string? Name,
    LedgerCategoryKind? Kind,
    int? SortOrder,
    bool? IsActive);

public sealed record LedgerCategoryUpdateRequest(
    string? Name,
    int? SortOrder,
    bool? IsActive);

public sealed record LedgerCategorySortOrderResponse(int SortOrder);

// --- Apuntes de caja ------------------------------------------------------

public sealed record CashAccountOptionResponse(
    int Id,
    string Name,
    bool IsActive,
    decimal OpeningBalance);

public sealed record CashEntryResponse(
    int Id,
    int CashAccountId,
    DateOnly Date,
    string Description,
    decimal Amount,
    int? CategoryId,
    bool IsFeePayment);

public sealed record CashEntryRowResponse(
    CashEntryResponse Entry,
    decimal BalanceAfter,
    LedgerCategoryResponse? Category,
    string? MemberName,
    int SupportingDocumentCount);

// Todo lo que necesita la pantalla de Caja: cuentas, filtros efectivos,
// categorías, meses del desplegable, filas con saldo acumulado y totales del
// filtro. Es el mismo modelo que devuelve ICashBookQueryService.
public sealed record CashBookPageResponse(
    DateOnly Today,
    IReadOnlyList<CashAccountOptionResponse> Accounts,
    int? AccountId,
    IReadOnlyList<LedgerCategoryResponse> Categories,
    IReadOnlyList<DateOnly> Months,
    IReadOnlyList<CashEntryRowResponse> Rows,
    decimal CurrentBalance,
    decimal TotalIncomes,
    decimal TotalExpenses,
    decimal TotalNet);

public sealed record CashEntryEditResponse(
    CashEntryResponse Entry,
    IReadOnlyList<LedgerCategoryResponse> Categories);

// El importe va con signo: positivo es una entrada y negativo una salida.
public sealed record CashEntryCreateRequest(
    int? CashAccountId,
    DateOnly? Date,
    string? Description,
    decimal? Amount,
    int? CategoryId);

public sealed record CashEntryUpdateRequest(
    DateOnly? Date,
    string? Description,
    decimal? Amount,
    int? CategoryId);

public sealed record CashFeePaymentRequest(
    int? MemberId,
    DateOnly? Month,
    decimal? Amount,
    DateOnly? Date,
    int? CashAccountId);

public sealed record CashFeePaymentResponse(
    IReadOnlyList<CashEntryResponse> Entries);

public sealed record CashFeeMonthResponse(
    DateOnly PeriodStart,
    decimal Amount,
    decimal Pending,
    bool Paid,
    bool Suggested);

public sealed record CashFeeMemberResponse(
    int MemberId,
    string Name,
    string? Alias,
    int? Number,
    bool HasMonthlyFee,
    IReadOnlyList<CashFeeMonthResponse> Months);

public sealed record CashFeeMemberSearchResponse(
    IReadOnlyList<CashFeeMemberResponse> Items);

// --- Reglas aprendidas ----------------------------------------------------

public sealed record CategoryRuleResponse(
    int Id,
    string MovementKey,
    string? DetailsKey,
    int CategoryId,
    LedgerCategoryResponse? Category,
    IReadOnlyList<LedgerCategoryResponse> Categories);

public sealed record CategoryRuleListResponse(
    IReadOnlyList<CategoryRuleResponse> Items);

public sealed record CategoryRuleCategoryRequest(int? CategoryId);

// --- Clasificar y movimientos --------------------------------------------

public enum LedgerMovementKind
{
    All,
    Expense,
    Income,
}

public sealed record LedgerAccountOptionResponse(int Id, string DisplayName);

public sealed record LedgerMovementResponse(
    int Id,
    DateOnly BookingDate,
    string Movement,
    string Details,
    decimal Amount,
    int? CategoryId);

public sealed record ClassificationCardResponse(
    LedgerMovementResponse Transaction,
    LedgerCategoryResponse? Suggested,
    IReadOnlyList<LedgerCategoryResponse> Categories);

public sealed record ClassificationQueueResponse(
    IReadOnlyList<LedgerAccountOptionResponse> Accounts,
    int? AccountId,
    LedgerMovementKind Kind,
    int PageNumber,
    int PageCount,
    int PageSize,
    int TotalPending,
    int SuggestedCount,
    IReadOnlyList<ClassificationCardResponse> Cards);

public sealed record ClassifyMovementRequest(int? CategoryId, RuleScope? Learn);

public sealed record MovementCategoryRequest(int? CategoryId);

public sealed record ClassifiedMovementRowResponse(
    LedgerMovementResponse Transaction,
    LedgerCategoryResponse? Category,
    IReadOnlyList<LedgerCategoryResponse> Options);

public sealed record MovementCategoryTotalResponse(
    string CategoryName,
    decimal Expenses,
    decimal Incomes,
    decimal Balance);

public sealed record ClassifiedMovementsResponse(
    IReadOnlyList<int> Years,
    int Year,
    int? CategoryId,
    IReadOnlyList<LedgerCategoryResponse> Categories,
    IReadOnlyList<ClassifiedMovementRowResponse> Rows,
    IReadOnlyList<MovementCategoryTotalResponse> Totals,
    decimal TotalExpenses,
    decimal TotalIncomes,
    decimal TotalBalance);

public sealed record ApplySuggestionsResponse(int Classified);

// --- Estado de cuentas ----------------------------------------------------

public sealed record AccountBalanceResponse(string Name, decimal Opening, decimal Closing);

public sealed record MonthlyStatementResponse(
    DateOnly Month,
    decimal BankIncomes,
    decimal BankExpenses,
    decimal BankTransfers,
    decimal BankClosing,
    decimal CashIncomes,
    decimal CashExpenses,
    decimal CashTransfers,
    decimal CashClosing,
    decimal Incomes,
    decimal Expenses,
    decimal Transfers,
    decimal Closing);

public sealed record StatementCategoryTotalResponse(
    CategoryTotalKind Kind,
    string? Name,
    decimal Amount);

public sealed record StatementBankMovementResponse(
    DateOnly Date,
    string Movement,
    string Details,
    decimal Amount,
    string? MemberAlias,
    string? MemberFullName,
    IReadOnlyList<string> Concepts,
    string? CategoryName);

public sealed record StatementCashMovementResponse(
    DateOnly Date,
    string Description,
    decimal Amount,
    string? CategoryName,
    string? MemberName);

public sealed record StatementMonthDetailResponse(
    DateOnly Month,
    IReadOnlyList<StatementBankMovementResponse> BankMovements,
    IReadOnlyList<StatementCashMovementResponse> CashMovements);

public sealed record StatementWarningResponse(
    AccountStatementWarningKind Kind,
    string AccountName);

// El informe completo más los totales que la página compone para la cabecera.
// Los importes de gastos van en positivo y los traspasos con su signo neto.
public sealed record AccountStatementResponse(
    DateOnly From,
    DateOnly To,
    IReadOnlyList<AccountBalanceResponse> BankBalances,
    IReadOnlyList<AccountBalanceResponse> CashBalances,
    decimal OpeningBank,
    decimal ClosingBank,
    decimal OpeningCash,
    decimal ClosingCash,
    decimal OpeningTotal,
    decimal ClosingTotal,
    IReadOnlyList<MonthlyStatementResponse> Months,
    IReadOnlyList<StatementCategoryTotalResponse> IncomeTotals,
    IReadOnlyList<StatementCategoryTotalResponse> ExpenseTotals,
    decimal Transfers,
    IReadOnlyList<StatementMonthDetailResponse> Details,
    IReadOnlyList<StatementWarningResponse> Warnings,
    decimal TotalIncomes,
    decimal TotalExpenses,
    decimal TotalTransfers);
