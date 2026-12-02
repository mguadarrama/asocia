using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Web.Auth;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Charges;

// Una cuota con sus pagos: registrar y eliminar pagos, anular la cuota.
[Authorize(Policy = Policies.Treasury)]
public sealed class DetailsModel(
    LocalTime clock,
    IFeeChargeService charges,
    IFeeChargeQueryService query,
    IPaymentReconciliationService reconciliation,
    IStringLocalizer<FeesText> localizer) : PageModel
{
    [BindProperty]
    public string? Reason { get; set; }

    public IStringLocalizer<FeesText> L => localizer;

    public LocalTime Clock => clock;

    public FeeChargeItem? Row { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        Row = await query.GetChargeAsync(id, ct);
        return Row is null ? NotFound() : Page();
    }

    public async Task<IActionResult> OnPostRemovePaymentAsync(int id, int paymentId, CancellationToken ct)
    {
        try
        {
            await charges.RemovePaymentAsync(paymentId, ct);
        }
        catch (KeyNotFoundException)
        {
            // Ya no existe: el estado deseado. Se sigue a la ficha.
        }
        catch (BankPaymentRemovalException)
        {
            // Viene del banco: no se borra suelto. Se enseña el error
            // traducido (sin comparar mensajes) y cómo deshacerlo.
            ModelState.AddModelError(string.Empty, localizer["Details_Error_BankPayment"]);
            return await PageWithRowAsync(id, ct);
        }
        catch (CashPaymentRemovalException)
        {
            // Es un apunte de caja: se borra desde Contabilidad → Caja, que
            // quita el apunte y el pago juntos.
            ModelState.AddModelError(string.Empty, localizer["Details_Error_CashPayment"]);
            return await PageWithRowAsync(id, ct);
        }

        return RedirectToPage("Details", new { id });
    }

    // Deshace la conciliación entera del movimiento que generó este pago
    // (todos sus pagos, aunque se repartieran entre varias cuotas) y vuelve
    // a la cuota. POST con antiforgery, como el resto de la ficha.
    public async Task<IActionResult> OnPostUndoReconciliationAsync(int id, int paymentId, CancellationToken ct)
    {
        var transactionId = await query.GetPaymentBankTransactionIdAsync(paymentId, ct);
        if (transactionId is null)
        {
            return NotFound();
        }

        try
        {
            await reconciliation.UndoAsync(transactionId.Value, ct);
        }
        catch (ReconciliationException)
        {
            return NotFound();
        }

        return RedirectToPage("Details", new { id });
    }

    public async Task<IActionResult> OnPostCancelAsync(int id, CancellationToken ct)
    {
        var row = await LoadAsync(id, ct);
        if (row is null)
        {
            return NotFound();
        }

        var reason = Reason?.Trim() ?? "";
        if (reason.Length == 0)
        {
            ModelState.AddModelError(nameof(Reason), localizer["Val_Required"]);
        }
        else if (reason.Length > 500)
        {
            ModelState.AddModelError(nameof(Reason), localizer["Validation_ReasonTooLong"]);
        }

        if (!ModelState.IsValid)
        {
            Row = row;
            return Page();
        }

        try
        {
            await charges.CancelAsync(new FeeChargeCancelCommand(id, reason), ct);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException)
        {
            // Ya estaba anulada (FeeValidationException también hereda de
            // InvalidOperationException; la página ya validó el motivo).
            ModelState.AddModelError(string.Empty, localizer["Error_AlreadyCancelled"]);
            Row = row;
            return Page();
        }

        return RedirectToPage("Details", new { id });
    }

    private async Task<IActionResult> PageWithRowAsync(int id, CancellationToken ct)
    {
        var row = await LoadAsync(id, ct);
        if (row is null)
        {
            return NotFound();
        }

        Row = row;
        return Page();
    }

    private Task<FeeChargeItem?> LoadAsync(int id, CancellationToken ct) =>
        query.GetChargeAsync(id, ct);
}
