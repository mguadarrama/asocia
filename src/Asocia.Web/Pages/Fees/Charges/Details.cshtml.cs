using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Charges;

// Una cuota con sus pagos: registrar y eliminar pagos, anular la cuota.
[Authorize(Policy = Policies.Treasury)]
public sealed class DetailsModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    LocalTime clock,
    IFeeChargeService charges,
    IPaymentReconciliationService reconciliation,
    IStringLocalizer<FeesText> localizer) : PageModel
{
    [BindProperty]
    public string? Reason { get; set; }

    public IStringLocalizer<FeesText> L => localizer;

    public LocalTime Clock => clock;

    public ChargeRow? Row { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var charge = await LoadAsync(id, ct);
        if (charge is null)
        {
            return NotFound();
        }

        var today = DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
        Row = ChargePresentation.ToRow(charge, today);
        return Page();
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
            var charge = await LoadAsync(id, ct);
            if (charge is null)
            {
                return NotFound();
            }

            var today = DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
            Row = ChargePresentation.ToRow(charge, today);
            return Page();
        }
        catch (CashPaymentRemovalException)
        {
            // Es un apunte de caja: se borra desde Contabilidad → Caja, que
            // quita el apunte y el pago juntos.
            ModelState.AddModelError(string.Empty, localizer["Details_Error_CashPayment"]);
            var charge = await LoadAsync(id, ct);
            if (charge is null)
            {
                return NotFound();
            }

            var today = DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
            Row = ChargePresentation.ToRow(charge, today);
            return Page();
        }

        return RedirectToPage("Details", new { id });
    }

    // Deshace la conciliación entera del movimiento que generó este pago
    // (todos sus pagos, aunque se repartieran entre varias cuotas) y vuelve
    // a la cuota. POST con antiforgery, como el resto de la ficha.
    public async Task<IActionResult> OnPostUndoReconciliationAsync(int id, int paymentId, CancellationToken ct)
    {
        var payment = await db.FeePayments
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == paymentId, ct);
        if (payment?.BankTransactionId is null)
        {
            return NotFound();
        }

        try
        {
            await reconciliation.UndoAsync(payment.BankTransactionId.Value, ct);
        }
        catch (ReconciliationException)
        {
            return NotFound();
        }

        return RedirectToPage("Details", new { id });
    }

    public async Task<IActionResult> OnPostCancelAsync(int id, CancellationToken ct)
    {
        var charge = await LoadAsync(id, ct);
        if (charge is null)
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
            var today = DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
            Row = ChargePresentation.ToRow(charge, today);
            return Page();
        }

        try
        {
            await charges.CancelAsync(id, reason, ct);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException)
        {
            ModelState.AddModelError(string.Empty, localizer["Error_AlreadyCancelled"]);
            var today = DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
            Row = ChargePresentation.ToRow(charge, today);
            return Page();
        }

        return RedirectToPage("Details", new { id });
    }

    private async Task<FeeCharge?> LoadAsync(int id, CancellationToken ct) =>
        await db.FeeCharges
            .AsNoTracking()
            .Include(c => c.Member)
            .Include(c => c.FeeType)
            .Include(c => c.Payments)
            .FirstOrDefaultAsync(c => c.Id == id, ct);
}
