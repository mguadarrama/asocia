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
public sealed class EditModel(AsociaDbContext db, IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    [BindProperty]
    public CashAccountInput Input { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var account = await db.CashAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id, ct);
        if (account is null)
        {
            return NotFound();
        }

        Input = new CashAccountInput
        {
            Name = account.Name,
            OpeningBalanceText = MoneyText.Format(account.OpeningBalance),
            OpeningDate = account.OpeningDate,
            IsActive = account.IsActive,
        };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        var account = await db.CashAccounts.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (account is null)
        {
            return NotFound();
        }

        var name = (Input.Name ?? "").Trim();
        if (name.Length == 0)
        {
            ModelState.AddModelError(string.Empty, L["Error_NameRequired"]);
        }
        else if (name.Length > 100)
        {
            ModelState.AddModelError(string.Empty, L["Error_NameTooLong"]);
        }
        else if (await db.CashAccounts.AnyAsync(a => a.Id != id && a.Name == name, ct))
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

        account.Name = name;
        account.OpeningBalance = balance;
        account.OpeningDate = Input.OpeningDate!.Value;
        account.IsActive = Input.IsActive;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(string.Empty, L["Error_NameDuplicate"]);
            return Page();
        }

        TempData["StatusMessage"] = L["CashAccounts_Updated"].Value;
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
