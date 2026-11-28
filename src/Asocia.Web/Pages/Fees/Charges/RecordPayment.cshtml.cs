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

// Registra un pago hecho a mano (efectivo, tarjeta...). Los que llegan por
// el banco los asigna la tarea 032 con el mismo servicio.
[Authorize(Policy = Policies.Treasury)]
public sealed class RecordPaymentModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    LocalTime clock,
    ICurrentMember current,
    IFeeChargeService charges,
    IStringLocalizer<FeesText> localizer) : PageModel
{
    [BindProperty]
    public string? AmountText { get; set; }

    [BindProperty]
    public DateOnly? PaidOn { get; set; }

    [BindProperty]
    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;

    [BindProperty]
    public string? Notes { get; set; }

    [BindProperty]
    public bool AllowOverpayment { get; set; }

    public IStringLocalizer<FeesText> L => localizer;

    public ChargeRow? Row { get; private set; }

    public async Task<IActionResult> OnGetAsync(int chargeId, CancellationToken ct)
    {
        var row = await LoadRowAsync(chargeId, ct);
        if (row is null)
        {
            return NotFound();
        }

        if (row.Status == FeeChargeStatus.Cancelled)
        {
            return RedirectToPage("Details", new { id = chargeId });
        }

        Row = row;
        AmountText ??= row.Pending > 0 ? MoneyText.Format(row.Pending) : "";
        PaidOn ??= DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int chargeId, CancellationToken ct)
    {
        var row = await LoadRowAsync(chargeId, ct);
        if (row is null)
        {
            return NotFound();
        }

        if (row.Status == FeeChargeStatus.Cancelled)
        {
            ModelState.AddModelError(string.Empty, localizer["Error_AlreadyCancelled"]);
        }

        if (!MoneyText.TryParse(AmountText, out var amount))
        {
            ModelState.AddModelError(
                nameof(AmountText),
                string.IsNullOrWhiteSpace(AmountText)
                    ? localizer["Validation_AmountRequired"]
                    : localizer["Validation_AmountInvalid"]);
        }
        else if (amount <= 0)
        {
            ModelState.AddModelError(nameof(AmountText), localizer["Validation_AmountPositive"]);
        }
        else if (MoneyText.DecimalPlaces(amount) > 2)
        {
            ModelState.AddModelError(nameof(AmountText), localizer["Validation_AmountDecimals"]);
        }

        if (PaidOn is null)
        {
            ModelState.AddModelError(nameof(PaidOn), localizer["Val_Required"]);
        }

        var notes = Notes?.Trim() ?? "";
        if (notes.Length > 500)
        {
            ModelState.AddModelError(nameof(Notes), localizer["Validation_NotesTooLong"]);
        }

        if (!ModelState.IsValid)
        {
            Row = row;
            return Page();
        }

        try
        {
            await charges.RecordPaymentAsync(
                chargeId,
                amount,
                PaidOn!.Value,
                Method,
                bankTransactionId: null,
                recordedByMemberId: current.MemberId,
                notes: notes.Length == 0 ? null : notes,
                allowOverpayment: AllowOverpayment,
                ct);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (FeeOverpaymentException)
        {
            ModelState.AddModelError(
                string.Empty,
                string.Format(
                    localizer["Error_Overpayment"].Value,
                    ChargePresentation.Money(amount),
                    ChargePresentation.Money(row.Pending)));
            Row = row;
            return Page();
        }
        catch (InvalidOperationException)
        {
            ModelState.AddModelError(string.Empty, localizer["Error_AlreadyCancelled"]);
            Row = row;
            return Page();
        }

        return RedirectToPage("Details", new { id = chargeId });
    }

    private async Task<ChargeRow?> LoadRowAsync(int chargeId, CancellationToken ct)
    {
        var charge = await db.FeeCharges
            .AsNoTracking()
            .Include(c => c.Member)
            .Include(c => c.FeeType)
            .Include(c => c.Payments)
            .FirstOrDefaultAsync(c => c.Id == chargeId, ct);
        if (charge is null)
        {
            return null;
        }

        var today = DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
        return ChargePresentation.ToRow(charge, today);
    }
}
