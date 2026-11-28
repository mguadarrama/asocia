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

namespace Asocia.Web.Pages.Ledger.CashAccounts;

[Authorize(Policy = Policies.Treasury)]
public sealed class CreateModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    [BindProperty]
    public CashAccountInput Input { get; set; } = new();

    public void OnGet()
    {
        Input.OpeningBalanceText = "0,00";
        Input.OpeningDate = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        Input.IsActive = true;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var name = (Input.Name ?? "").Trim();
        if (name.Length == 0)
        {
            ModelState.AddModelError(string.Empty, L["Error_NameRequired"]);
        }
        else if (name.Length > 100)
        {
            ModelState.AddModelError(string.Empty, L["Error_NameTooLong"]);
        }
        else if (await db.CashAccounts.AnyAsync(a => a.Name == name, ct))
        {
            ModelState.AddModelError(string.Empty, L["Error_NameDuplicate"]);
        }

        var balance = ValidateOpeningBalance();
        if (Input.OpeningDate is null)
        {
            ModelState.AddModelError(string.Empty, L["CashAccounts_Error_OpeningDateRequired"]);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var account = new CashAccount
        {
            Name = name,
            OpeningBalance = balance,
            OpeningDate = Input.OpeningDate!.Value,
            IsActive = Input.IsActive,
        };
        db.CashAccounts.Add(account);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Carrera con otra alta del mismo nombre: el indice unico manda.
            ModelState.AddModelError(string.Empty, L["Error_NameDuplicate"]);
            return Page();
        }

        TempData["StatusMessage"] = L["CashAccounts_Created"].Value;
        return RedirectToPage("/Ledger/CashAccounts/Index");
    }

    private decimal ValidateOpeningBalance()
    {
        if (!MoneyText.TryParse(Input.OpeningBalanceText, out var balance))
        {
            ModelState.AddModelError(
                string.Empty,
                string.IsNullOrWhiteSpace(Input.OpeningBalanceText)
                    ? L["CashAccounts_Error_OpeningBalanceRequired"]
                    : L["CashAccounts_Error_OpeningBalanceInvalid"]);
            return 0;
        }

        if (MoneyText.DecimalPlaces(balance) > 2)
        {
            ModelState.AddModelError(string.Empty, L["CashAccounts_Error_OpeningBalanceDecimals"]);
        }

        return balance;
    }
}
