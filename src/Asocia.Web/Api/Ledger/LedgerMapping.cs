using Asocia.Core.Ledger;

namespace Asocia.Web.Api.Ledger;

// Paso de los records de Core a los DTOs de la API. Sin lógica: solo nombres
// y listas, para que el contrato no dependa de las entidades de EF. Los
// totales del Estado de cuentas son sumas de los importes ya calculados por
// el informe (los mismos que suma la página para la cabecera).
internal static class LedgerMapping
{
    // --- Cajas de efectivo ------------------------------------------------

    public static CashAccountResponse ToResponse(this CashAccountItem account) =>
        new(account.Id, account.Name, account.OpeningBalance, account.OpeningDate, account.IsActive);

    public static CashAccountRowResponse ToResponse(this CashAccountRow row) =>
        new(
            row.Account.Id,
            row.Account.Name,
            row.Account.OpeningBalance,
            row.Account.OpeningDate,
            row.Account.IsActive,
            row.Balance);

    public static CashAccountOptionResponse ToResponse(this CashAccountOption account) =>
        new(account.Id, account.Name, account.IsActive, account.OpeningBalance);

    // --- Categorías -------------------------------------------------------

    public static LedgerCategoryResponse ToResponse(this LedgerCategoryItem category) =>
        new(category.Id, category.Name, category.Kind, category.SortOrder, category.IsActive);

    public static LedgerCategoryResponse? ToResponseOrNull(this LedgerCategoryItem? category) =>
        category is null ? null : category.ToResponse();

    // --- Apuntes de caja --------------------------------------------------

    public static CashEntryResponse ToResponse(this CashEntryItem entry) =>
        new(
            entry.Id,
            entry.CashAccountId,
            entry.Date,
            entry.Description,
            entry.Amount,
            entry.CategoryId,
            entry.IsFeePayment);

    public static CashEntryRowResponse ToResponse(this CashEntryRow row) =>
        new(
            row.Entry.ToResponse(),
            row.BalanceAfter,
            row.Category.ToResponseOrNull(),
            row.MemberName,
            row.SupportingDocumentCount);

    public static CashBookPageResponse ToResponse(this CashBookPage page) =>
        new(
            page.Today,
            [.. page.Accounts.Select(ToResponse)],
            page.AccountId,
            [.. page.Categories.Select(ToResponse)],
            [.. page.Months],
            [.. page.Rows.Select(ToResponse)],
            page.CurrentBalance,
            page.TotalIncomes,
            page.TotalExpenses,
            page.TotalIncomes - page.TotalExpenses);

    public static CashEntryEditResponse ToResponse(this CashEntryEdit edit) =>
        new(edit.Entry.ToResponse(), [.. edit.Categories.Select(ToResponse)]);

    public static CashFeeMonthResponse ToResponse(this CashFeeMonth month) =>
        new(month.PeriodStart, month.Amount, month.Pending, month.Paid, month.Suggested);

    public static CashFeeMemberResponse ToResponse(this CashFeeMember member) =>
        new(
            member.MemberId,
            member.Name,
            member.Alias,
            member.Number,
            member.HasMonthlyFee,
            [.. member.Months.Select(ToResponse)]);

    // --- Reglas aprendidas ------------------------------------------------

    public static CategoryRuleResponse ToResponse(this CategoryRuleRow row) =>
        new(
            row.Rule.Id,
            row.Rule.MovementKey,
            row.Rule.DetailsKey,
            row.Rule.CategoryId,
            row.Rule.Category.ToResponseOrNull(),
            [.. row.Categories.Select(ToResponse)]);

    // --- Clasificar y movimientos ----------------------------------------

    public static LedgerMovementResponse ToResponse(this BankMovementItem movement) =>
        new(
            movement.Id,
            movement.BookingDate,
            movement.Movement,
            movement.Details,
            movement.Amount,
            movement.CategoryId);

    public static LedgerAccountOptionResponse ToResponse(this BankAccountOption account) =>
        new(account.Id, account.DisplayName);

    public static ClassificationCardResponse ToResponse(this ClassificationCard card) =>
        new(
            card.Transaction.ToResponse(),
            card.Suggested.ToResponseOrNull(),
            [.. card.Categories.Select(ToResponse)]);

    public static ClassificationQueueResponse ToResponse(
        this ClassificationQueue queue, int pageSize) =>
        new(
            [.. queue.Accounts.Select(ToResponse)],
            queue.AccountId,
            LedgerMovementKindMapping.ToKind(queue.Kind),
            queue.PageNumber,
            queue.PageCount,
            pageSize,
            queue.TotalPending,
            queue.SuggestedCount,
            [.. queue.Cards.Select(ToResponse)]);

    public static ClassifiedMovementRowResponse ToResponse(this ClassifiedMovementRow row) =>
        new(
            row.Transaction.ToResponse(),
            row.Category.ToResponseOrNull(),
            [.. row.Options.Select(ToResponse)]);

    public static MovementCategoryTotalResponse ToResponse(this MovementCategoryTotal total) =>
        new(total.CategoryName, total.Expenses, total.Incomes, total.Balance);

    public static ClassifiedMovementsResponse ToResponse(this ClassifiedMovements movements) =>
        new(
            [.. movements.Years],
            movements.Year,
            movements.CategoryId,
            [.. movements.Categories.Select(ToResponse)],
            [.. movements.Rows.Select(ToResponse)],
            [.. movements.Totals.Select(ToResponse)],
            movements.TotalExpenses,
            movements.TotalIncomes,
            movements.TotalIncomes - movements.TotalExpenses);

    // --- Estado de cuentas ------------------------------------------------

    public static AccountStatementResponse ToResponse(this AccountStatementReport report) =>
        new(
            report.From,
            report.To,
            [.. report.BankBalances.Select(ToResponse)],
            [.. report.CashBalances.Select(ToResponse)],
            report.OpeningBank,
            report.ClosingBank,
            report.OpeningCash,
            report.ClosingCash,
            report.OpeningTotal,
            report.ClosingTotal,
            [.. report.Months.Select(ToResponse)],
            [.. report.IncomeTotals.Select(ToResponse)],
            [.. report.ExpenseTotals.Select(ToResponse)],
            report.Transfers,
            [.. report.Details.Select(ToResponse)],
            [.. report.Warnings.Select(ToResponse)],
            report.Months.Sum(m => m.Incomes),
            report.Months.Sum(m => m.Expenses),
            report.Months.Sum(m => m.Transfers));

    private static AccountBalanceResponse ToResponse(this AccountBalance balance) =>
        new(balance.Name, balance.Opening, balance.Closing);

    private static MonthlyStatementResponse ToResponse(this MonthlyStatement month) =>
        new(
            month.Month,
            month.BankIncomes,
            month.BankExpenses,
            month.BankTransfers,
            month.BankClosing,
            month.CashIncomes,
            month.CashExpenses,
            month.CashTransfers,
            month.CashClosing,
            month.Incomes,
            month.Expenses,
            month.Transfers,
            month.Closing);

    private static StatementCategoryTotalResponse ToResponse(this CategoryTotal total) =>
        new(total.Kind, total.Name, total.Amount);

    private static StatementMonthDetailResponse ToResponse(this MonthDetail detail) =>
        new(
            detail.Month,
            [.. detail.BankMovements.Select(ToResponse)],
            [.. detail.CashMovements.Select(ToResponse)]);

    private static StatementBankMovementResponse ToResponse(this BankMovementRow movement) =>
        new(
            movement.Date,
            movement.Movement,
            movement.Details,
            movement.Amount,
            movement.MemberAlias,
            movement.MemberFullName,
            [.. movement.CoverageConcepts],
            movement.CategoryName);

    private static StatementCashMovementResponse ToResponse(this CashMovementRow movement) =>
        new(
            movement.Date,
            movement.Description,
            movement.Amount,
            movement.CategoryName,
            movement.MemberName);

    private static StatementWarningResponse ToResponse(this AccountStatementWarning warning) =>
        new(warning.Kind, warning.AccountName);
}

// Traducción entre el enum del contrato y el valor que entiende
// ILedgerMovementQueryService ("all", "expense", "income").
internal static class LedgerMovementKindMapping
{
    public static LedgerMovementKind ToKind(string? value) => value switch
    {
        "expense" => LedgerMovementKind.Expense,
        "income" => LedgerMovementKind.Income,
        _ => LedgerMovementKind.All,
    };

    public static string ToQueryValue(this LedgerMovementKind kind) => kind switch
    {
        LedgerMovementKind.Expense => "expense",
        LedgerMovementKind.Income => "income",
        _ => "all",
    };
}
