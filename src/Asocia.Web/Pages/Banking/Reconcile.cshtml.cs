using System.Globalization;
using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Pages.Fees.Charges;
using Asocia.Web.Resources.Banking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Banking;

// Revisión de ingresos sin revisar: la app propone socio y mes, el
// tesorero confirma, corrige, asigna a mano o marca qué es. Cada fila se
// confirma con htmx sin recargar (el parcial sustituye la fila); sin
// JavaScript el formulario hace POST normal y redirige (PRG).
//
// Las consultas, las reglas de meses y la confirmación viven en
// IReconciliationReviewService; la página traduce los errores por su código.
[Authorize(Policy = Policies.Treasury)]
public sealed class ReconcileModel(
    IReconciliationReviewService review,
    IPaymentReconciliationService reconciliation,
    ICurrentMember current,
    IStringLocalizer<BankingText> localizer) : PageModel
{
    // Umbral fijo: la puntación mínima ya no se edita en la pantalla.
    public const double DefaultMinScore = ReconcileRules.DefaultMinScore;

    public IStringLocalizer<BankingText> L => localizer;

    public IReadOnlyList<BankAccountSummary> Accounts { get; private set; } = [];

    public int? AccountId { get; private set; }

    public List<PendingRow> Rows { get; private set; } = [];

    // Se mantiene para los enlaces antiguos y los tests: siempre vale el
    // umbral fijo.
    public double MinScore => DefaultMinScore;

    public int ConfirmableCount { get; private set; }

    // Total de ingresos pendientes de la cuenta (todas las páginas) y
    // página actual.
    public int TotalPending { get; private set; }

    public int PageNumber { get; private set; } = 1;

    public int PageCount { get; private set; } = 1;

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(int? accountId, int? page, string? minScore, CancellationToken ct)
    {
        _ = minScore;
        await LoadPageAsync(accountId, page, ct);
    }

    public async Task<IActionResult> OnPostConfirmAsync(
        int transactionId,
        int? accountId,
        int? page,
        int memberId,
        int[] chargeIds,
        string? chosenMonth,
        int[] extraChargeIds,
        bool learnAlias,
        bool allowOverpayment,
        string? minScore,
        CancellationToken ct)
    {
        _ = minScore;
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        Exception? failure = null;
        try
        {
            // El mes que falte y la confirmación del pago van en la misma
            // transacción dentro del servicio: si la confirmación falla (por
            // ejemplo, por un exceso sin autorizar), no queda ningún cargo
            // creado a medias.
            await review.ConfirmAsync(
                new ReconcileConfirmCommand(
                    transactionId,
                    memberId,
                    chargeIds,
                    ParseMonth(chosenMonth),
                    extraChargeIds,
                    learnAlias,
                    allowOverpayment,
                    reviewer.Value),
                ct);
        }
        catch (Exception ex) when (ex is ReconciliationException
            || ex is FeeOverpaymentException
            || ex is KeyNotFoundException
            || ex is InvalidOperationException
            || ex is ArgumentException)
        {
            failure = ex;
        }

        if (failure is not null)
        {
            return await ConfirmFailedAsync(
                transactionId, accountId, page, memberId, chosenMonth,
                extraChargeIds, learnAlias, failure, ct);
        }

        if (IsHtmx())
        {
            var done = await LoadDoneAsync(transactionId, ct);
            return Partial("_ReconcileDone", done with
            {
                AccountId = accountId,
                MinScore = DefaultMinScore,
            });
        }

        return RedirectToPage("/Banking/Reconcile", new { accountId, page });
    }

    public async Task<IActionResult> OnPostNotAFeeAsync(
        int transactionId, int? accountId, int? page, string? minScore, CancellationToken ct)
    {
        _ = minScore;
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        try
        {
            await reconciliation.MarkNotAFeeAsync(transactionId, reviewer.Value, ct);
        }
        catch (Exception ex) when (ex is ReconciliationException
            || ex is KeyNotFoundException
            || ex is InvalidOperationException)
        {
            return await ConfirmFailedAsync(transactionId, accountId, page, null, null, [], false, ex, ct);
        }

        if (IsHtmx())
        {
            var done = await LoadDoneAsync(transactionId, ct);
            return Partial("_ReconcileDone", done with
            {
                AccountId = accountId,
                MinScore = DefaultMinScore,
            });
        }

        StatusMessage = localizer["Reconcile_NotAFeeSummary"];
        return RedirectToPage("/Banking/Reconcile", new { accountId, page });
    }

    public async Task<IActionResult> OnPostIgnoreAsync(
        int transactionId, int? accountId, int? page, string? minScore, CancellationToken ct)
    {
        _ = minScore;
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        try
        {
            await reconciliation.IgnoreAsync(transactionId, reviewer.Value, ct);
        }
        catch (Exception ex) when (ex is ReconciliationException
            || ex is KeyNotFoundException
            || ex is InvalidOperationException)
        {
            return await ConfirmFailedAsync(transactionId, accountId, page, null, null, [], false, ex, ct);
        }

        if (IsHtmx())
        {
            var done = await LoadDoneAsync(transactionId, ct);
            return Partial("_ReconcileDone", done with
            {
                AccountId = accountId,
                MinScore = DefaultMinScore,
            });
        }

        StatusMessage = localizer["Reconcile_IgnoredSummary"];
        return RedirectToPage("/Banking/Reconcile", new { accountId, page });
    }

    public async Task<IActionResult> OnPostUndoAsync(
        int transactionId, int? accountId, int? page, string? minScore, CancellationToken ct)
    {
        _ = minScore;
        try
        {
            await reconciliation.UndoAsync(transactionId, ct);
        }
        catch (Exception ex) when (ex is ReconciliationException
            || ex is KeyNotFoundException
            || ex is InvalidOperationException)
        {
            return await ConfirmFailedAsync(transactionId, accountId, page, null, null, [], false, ex, ct);
        }

        if (IsHtmx())
        {
            await LoadPageAsync(accountId, page, ct);
            var row = Rows.FirstOrDefault(r => r.Transaction.Id == transactionId);
            if (row is null)
            {
                return BadRequest();
            }

            return Partial("_ReconcileRow", row);
        }

        return RedirectToPage("/Banking/Reconcile", new { accountId, page });
    }

    // Confirma de golpe los ingresos cuya mejor sugerencia llega al umbral
    // fijo y decide por sí sola. La masiva usa el mes de SuggestMonth para
    // los socios con cuota mensual y actúa sobre todos los pendientes, no
    // solo sobre la página visible. Siempre redirige.
    public async Task<IActionResult> OnPostConfirmAllAsync(
        int? accountId, int? page, string? minScore, CancellationToken ct)
    {
        _ = minScore;
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        var loaded = await LoadPageAsync(accountId, page, ct);
        if (!loaded || AccountId is null)
        {
            return Page();
        }

        try
        {
            var result = await reconciliation.ConfirmAllAsync(
                AccountId.Value, DefaultMinScore, reviewer.Value, ct);
            StatusMessage = string.Format(
                localizer["Reconcile_ConfirmAll_Done"], result.Confirmed, result.Skipped);
        }
        catch (Exception ex) when (ex is ReconciliationException
            || ex is FeeOverpaymentException
            || ex is KeyNotFoundException
            || ex is InvalidOperationException
            || ex is ArgumentException)
        {
            ErrorMessage = string.Format(localizer["Error_Confirm_Failed"], FriendlyConfirmError(ex));
        }

        return RedirectToPage("/Banking/Reconcile", new { accountId = AccountId, page = PageNumber });
    }

    // Buscador de socios para asignar a mano. Con htmx devuelve solo los
    // resultados; sin la cabecera HX-Request renderiza la página completa
    // con los resultados y el mes de esa fila (también sin JS).
    public async Task<IActionResult> OnGetSearchMembersAsync(
        int assign, string? q, int? accountId, int? page, string? minScore, CancellationToken ct)
    {
        _ = minScore;

        var result = await review.SearchMembersAsync(accountId, page ?? 1, assign, q, ct);
        if (result is null)
        {
            // Sin cuentas no hay nada que asignar: se comporta como la
            // página vacía (el parcial con la lista de socios vacía).
            if (IsHtmx())
            {
                return Partial("_MemberPicker", new MemberPicker(assign, [], null, 1, DefaultMinScore));
            }

            return NotFound();
        }

        Apply(result.Page);
        var picker = new MemberPicker(assign, result.Members, AccountId, PageNumber, DefaultMinScore);

        if (IsHtmx())
        {
            return Partial("_MemberPicker", picker);
        }

        if (!result.TransactionOnPage)
        {
            return NotFound();
        }

        var index = Rows.FindIndex(r => r.Transaction.Id == assign);
        Rows[index] = Rows[index] with { Picker = picker };
        return Page();
    }

    public string FormatScore(double score) =>
        string.Format(localizer["Reconcile_Score"], score);

    // Clase de la etiqueta de seguridad para la vista: la correspondencia
    // entre clave y color vive aquí, no en números dentro del marcado.
    public static string ConfidenceBadgeClass(SuggestionConfidence confidence) =>
        confidence == SuggestionConfidence.High ? "ok"
        : confidence == SuggestionConfidence.Medium ? "info"
        : "warn";

    // Clave de traducción de la etiqueta, con el mismo nombre que el enum.
    public static string ConfidenceLabel(SuggestionConfidence confidence) =>
        $"Reconcile_Confidence_{confidence}";

    public string ReasonLabel(MatchReason reason) => localizer[$"Reason_{reason}"];

    // Si la fecha del desplegable se entiende, se normaliza al primer día del
    // mes; si no, el servicio propone el mes.
    private static DateOnly? ParseMonth(string? value) =>
        DateText.TryParse(value, out var date)
            ? new DateOnly(date.Year, date.Month, 1)
            : null;

    private async Task<bool> LoadPageAsync(int? accountId, int? page, CancellationToken ct)
    {
        var list = await review.LoadAsync(accountId, page ?? 1, ct);
        if (list is null)
        {
            Apply(new ReconcileList([], null, [], 0, 1, 1, 0));
            return false;
        }

        Apply(list);
        return true;
    }

    private void Apply(ReconcileList list)
    {
        Accounts = list.Accounts;
        AccountId = list.AccountId;
        TotalPending = list.TotalPending;
        PageNumber = list.PageNumber;
        PageCount = list.PageCount;
        ConfirmableCount = list.ConfirmableCount;
        Rows = list.Rows
            .Select(row => new PendingRow(row, AccountId, PageNumber, DefaultMinScore))
            .ToList();
    }

    private async Task<DoneRow> LoadDoneAsync(int transactionId, CancellationToken ct)
    {
        var done = await review.GetDoneAsync(transactionId, ct);
        if (done is null)
        {
            return new DoneRow(transactionId, BankTransactionStatus.Unreviewed, null, []);
        }

        var culture = CultureInfo.CurrentCulture;
        var concepts = done.Concepts
            .Select(c => RecurringFeeCalendar.TryParseConcept(c, out var month)
                ? RecurringFeeCalendar.FormatMonth(month, culture)
                : c)
            .Distinct()
            .ToList();

        return new DoneRow(transactionId, done.Status, done.MemberName, concepts);
    }

    // Cada código de error tiene su texto en BankingText: nunca se enseña
    // ex.Message (castellano del servicio). El pago de más, además, ofrece
    // reintentar aceptándolo en la última cuota (BuildRetryAsync).
    private string FriendlyConfirmError(Exception ex) => ex switch
    {
        ReconciliationException rex => rex.Code switch
        {
            ReconciliationErrorCode.TransactionAlreadyReviewed => localizer["Reconcile_Error_AlreadyReviewed"],
            ReconciliationErrorCode.TransactionNotIncome => localizer["Reconcile_Error_NotIncome"],
            ReconciliationErrorCode.ChargeOfAnotherMember => localizer["Reconcile_Error_NotMemberCharge"],
            ReconciliationErrorCode.ChargeCancelled => localizer["Reconcile_Error_CancelledCharge"],
            ReconciliationErrorCode.ChargeAlreadyPaid => localizer["Reconcile_Error_PaidCharge"],
            ReconciliationErrorCode.ChargesExceedAmount => localizer["Reconcile_Error_TooManyCharges"],
            ReconciliationErrorCode.NoChargesGiven => localizer["Reconcile_Error_NoMonthlyFee"],
            _ => localizer["Reconcile_Error_NotFound"],
        },
        FeeChargeOutsideMembershipException => localizer["Reconcile_Error_OutsideMembership"],
        FeeOverpaymentException over => string.Format(
            localizer["Error_Overpayment_Remaining"],
            ChargePresentation.Money(over.Attempted - over.Pending)),
        KeyNotFoundException => localizer["Reconcile_Error_NotFound"],
        _ => localizer["Reconcile_Error_Unexpected"],
    };

    private async Task<IActionResult> ConfirmFailedAsync(
        int transactionId,
        int? accountId,
        int? page,
        int? memberId,
        string? chosenMonth,
        int[] extraChargeIds,
        bool learnAlias,
        Exception error,
        CancellationToken ct)
    {
        await LoadPageAsync(accountId, page, ct);
        var failed = Rows.FirstOrDefault(r => r.Transaction.Id == transactionId);
        if (failed is null)
        {
            // El movimiento ya no está pendiente: doble envío tras confirmar
            // (o ya revisado por otro lado). Se enseña su estado en lugar
            // de un 400.
            var already = await LoadDoneAsync(transactionId, ct);
            if (already.Status == BankTransactionStatus.Unreviewed)
            {
                return BadRequest();
            }

            var done = already with
            {
                AccountId = accountId,
                MinScore = DefaultMinScore,
            };
            if (IsHtmx())
            {
                return Partial("_ReconcileDone", done);
            }

            return RedirectToPage("/Banking/Reconcile", new { accountId, page });
        }

        // Con recarga y sin ella se devuelve la fila con el error visible;
        // el pago de más, además, trae el formulario de reintento (con el
        // mismo mes y socio) para que funcione también sin JavaScript.
        OverpaymentRetry? retry = null;
        if (error is FeeOverpaymentException over && memberId.HasValue)
        {
            retry = BuildRetry(
                memberId.Value, chosenMonth, extraChargeIds, learnAlias,
                over.Attempted - over.Pending, failed);
        }

        string message;
        int? errorMemberId = null;
        if (error is ReconciliationException rex && rex.Code == ReconciliationErrorCode.NoChargesGiven)
        {
            message = localizer["Reconcile_Error_NoMonthlyFee"];
            errorMemberId = memberId;
        }
        else
        {
            message = string.Format(
                localizer["Error_Confirm_Failed"], FriendlyConfirmError(error));
        }

        if (IsHtmx())
        {
            return Partial("_ReconcileRow", failed with { Error = message, ErrorMemberId = errorMemberId, Retry = retry });
        }

        Rows[Rows.IndexOf(failed)] = failed with { Error = message, ErrorMemberId = errorMemberId, Retry = retry };
        return Page();
    }

    // Datos del reintento con pago de más: mes elegido y cargos extra para
    // reenviarlos tal cual.
    private static OverpaymentRetry? BuildRetry(
        int memberId,
        string? chosenMonth,
        int[] extraChargeIds,
        bool learnAlias,
        decimal remaining,
        PendingRow failed)
    {
        var suggestion = failed.Suggestions.FirstOrDefault(s => s.MemberId == memberId);
        var name = suggestion?.MemberName;
        if (name is null)
        {
            var picker = failed.Picker?.Members.FirstOrDefault(m => m.MemberId == memberId);
            if (picker is null)
            {
                return null;
            }

            name = picker.MemberName;
        }

        var month = chosenMonth ?? suggestion?.SuggestedMonth?.ToString("yyyy-MM-dd");
        return new OverpaymentRetry(
            memberId, name, month, extraChargeIds, remaining, learnAlias);
    }

    private bool IsHtmx() =>
        string.Equals(Request.Headers["HX-Request"], "true", StringComparison.OrdinalIgnoreCase);

    public sealed record PendingRow(
        ReconcileRow Row,
        int? AccountId,
        int PageNumber,
        double MinScore,
        string? Error = null,
        int? ErrorMemberId = null,
        OverpaymentRetry? Retry = null,
        MemberPicker? Picker = null)
    {
        public BankMovementSummary Transaction => Row.Transaction;

        public IReadOnlyList<ReconcileSuggestion> Suggestions => Row.Suggestions;

        public bool Ambiguous => Row.Ambiguous;
    }

    public sealed record OverpaymentRetry(
        int MemberId,
        string MemberName,
        string? ChosenMonth,
        int[] ExtraChargeIds,
        decimal Remaining,
        bool LearnAlias);

    public sealed record DoneRow(
        int TransactionId,
        BankTransactionStatus Status,
        string? MemberName,
        List<string> Concepts,
        int? AccountId = null,
        double MinScore = DefaultMinScore);

    public sealed record MemberPicker(
        int TransactionId,
        IReadOnlyList<ReconcileMemberOption> Members,
        int? AccountId,
        int PageNumber,
        double MinScore);
}
