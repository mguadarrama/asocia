using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Pages.Fees;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger.Cash;

// Edicion de un apunte de caja. Los cobros de cuota no cambian de importe
// ni de fecha: esos dos campos se muestran de solo lectura y el servicio
// rechaza cualquier intento de cambiarlos.
[Authorize(Policy = Policies.Treasury)]
public sealed class EditModel(
    AsociaDbContext db,
    ICashBookService cashBook,
    IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    [BindProperty]
    public CashEntryInput Input { get; set; } = new();

    public CashEntry? Entry { get; private set; }

    public List<LedgerCategory> Categories { get; private set; } = [];

    public bool FeeLocked => Entry?.FeePaymentId is not null;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var entry = await LoadAsync(id, ct);
        if (entry is null)
        {
            return NotFound();
        }

        FillInput(entry);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        var entry = await LoadAsync(id, ct);
        if (entry is null)
        {
            return NotFound();
        }

        Entry = entry;
        var locked = entry.FeePaymentId is not null;

        if (!MoneyText.TryParse(Input.AmountText, out var amount) || amount <= 0)
        {
            ModelState.AddModelError(string.Empty, L["Cash_Error_AmountInvalid"]);
        }

        if (Input.Date is null)
        {
            ModelState.AddModelError(string.Empty, L["Cash_Error_DateRequired"]);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        // En un cobro de cuota se reenvian el importe y la fecha originales:
        // el servicio los protege, y asi un formulario manipulado no cambia
        // la contabilidad del pago.
        var finalAmount = locked ? entry.Amount : (Input.IsOut ? -amount : amount);
        var finalDate = locked ? entry.Date : Input.Date!.Value;

        try
        {
            await cashBook.UpdateEntryAsync(
                entry.Id, finalDate, Input.Description, finalAmount, Input.CategoryId, null, ct);
        }
        catch (Exception ex) when (ex is ArgumentException
            || ex is KeyNotFoundException
            || ex is InvalidOperationException)
        {
            ModelState.AddModelError(string.Empty, ex is InvalidOperationException
                ? L["Cash_Edit_FeeLocked"]
                : L["Cash_Error_InvalidData"]);
            return Page();
        }

        TempData["StatusMessage"] = L["Cash_EntryUpdated"].Value;
        return RedirectToPage("/Ledger/Cash/Index", new { cashAccountId = entry.CashAccountId });
    }

    private async Task<CashEntry?> LoadAsync(int id, CancellationToken ct)
    {
        var entry = await db.CashEntries
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entry is null)
        {
            return null;
        }

        Categories = await db.LedgerCategories
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.Kind)
            .ThenBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ToListAsync(ct);
        return entry;
    }

    private void FillInput(CashEntry entry)
    {
        Input = new CashEntryInput
        {
            Date = entry.Date,
            Description = entry.Description,
            Type = entry.Amount < 0 ? "out" : "in",
            AmountText = Math.Abs(entry.Amount).ToString("N2", System.Globalization.CultureInfo.CurrentCulture),
            CategoryId = entry.CategoryId,
        };
    }
}
