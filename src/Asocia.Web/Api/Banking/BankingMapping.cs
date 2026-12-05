using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;

namespace Asocia.Web.Api.Banking;

// Paso de los records de Core a los DTOs de la API. Sin lógica: solo nombres
// y listas, para que el contrato no dependa de las entidades de EF.
internal static class BankingMapping
{
    public static BankAccountSummaryResponse ToResponse(this BankAccountSummary account) =>
        new(account.Id, account.DisplayName, account.MaskedIban);

    public static BankAccountDetailsResponse ToResponse(this BankAccountDetails account) =>
        new(account.Id, account.DisplayName, account.Iban, account.ParserKey, account.CreatedAtUtc);

    public static BankMovementResponse ToResponse(this BankMovementListItem movement) =>
        new(
            movement.Id,
            movement.BookingDate,
            movement.ValueDate,
            movement.Movement,
            movement.Details,
            movement.Amount,
            movement.Balance,
            movement.Status,
            movement.MemberId,
            movement.MemberAlias,
            movement.MemberName,
            [.. movement.Concepts],
            movement.CategoryId,
            movement.CategoryName,
            movement.SupportingDocumentCount);

    public static BankMovementKind ToKind(string value) => value switch
    {
        "income" => BankMovementKind.Income,
        "expense" => BankMovementKind.Expense,
        _ => BankMovementKind.All,
    };

    public static string ToQueryValue(this BankMovementKind kind) => kind switch
    {
        BankMovementKind.Income => "income",
        BankMovementKind.Expense => "expense",
        _ => "all",
    };

    public static ReconcileDebtOptionResponse ToResponse(this ReconcileDebtOption debt) =>
        new(debt.ChargeId, debt.Concept, debt.Pending);

    public static ReconcileMonthChoiceResponse ToResponse(this ReconcileMonthChoice choice) =>
        new(
            choice.PeriodStart,
            choice.ChargeId,
            choice.Amount,
            choice.Pending,
            choice.Exists,
            choice.Suggested,
            choice.IsPaid);

    public static ReconcileSuggestionResponse ToResponse(this ReconcileSuggestion suggestion) =>
        new(
            suggestion.MemberId,
            suggestion.MemberName,
            suggestion.MemberNumber,
            suggestion.MemberAlias,
            [.. suggestion.FeeChargeIds],
            suggestion.Score,
            [.. suggestion.Reasons],
            suggestion.Confidence,
            [.. suggestion.Charges.Select(ToResponse)],
            suggestion.HasMonthlyFee,
            [.. suggestion.MonthChoices.Select(ToResponse)],
            [.. suggestion.CoveredMonths],
            [.. suggestion.ExtraCharges.Select(ToResponse)],
            suggestion.SuggestedMonth);

    public static BankMovementSummaryResponse ToResponse(this BankMovementSummary movement) =>
        new(movement.Id, movement.BookingDate, movement.Movement, movement.Details, movement.Amount);

    public static ReconcileRowResponse ToResponse(this ReconcileRow row) =>
        new(
            row.Transaction.ToResponse(),
            [.. row.Suggestions.Select(ToResponse)],
            row.Ambiguous);

    public static ReconcileListResponse ToResponse(this ReconcileList list) =>
        new(
            [.. list.Accounts.Select(ToResponse)],
            list.AccountId,
            [.. list.Rows.Select(ToResponse)],
            list.TotalPending,
            list.PageNumber,
            list.PageCount,
            ReconcileRules.PageSize,
            list.ConfirmableCount);

    public static ReconcileMemberOptionResponse ToResponse(this ReconcileMemberOption member) =>
        new(
            member.MemberId,
            member.MemberName,
            member.MemberNumber,
            member.HasMonthlyFee,
            member.SuggestedMonth,
            [.. member.MonthChoices.Select(ToResponse)],
            [.. member.ExtraCharges.Select(ToResponse)],
            member.MemberAlias);

    public static ReconcileDoneResponse ToResponse(this ReconcileDone done, int transactionId) =>
        new(transactionId, done.Status, done.MemberName, [.. done.Concepts]);
}
