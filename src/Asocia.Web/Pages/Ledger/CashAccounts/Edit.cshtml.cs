using Asocia.Core.Ledger;
using Asocia.Web.Auth;
using Asocia.Web.Pages.Fees;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger.CashAccounts;

// Edicion de una caja de efectivo. Mismo criterio que el alta: el formato
// del saldo se valida aqui y las reglas del nombre, en el servicio.
[Authorize(Policy = Policies.Treasury)]
public sealed class EditModel(
    ICashAccountService accounts,
    IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    [BindProperty]
    public CashAccountInput Input { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var account = await accounts.GetAsync(id, ct);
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
        var balanceOk = TryReadOpeningBalance();
        if (Input.OpeningDate is null)
        {
            ModelState.AddModelError(string.Empty, L["CashAccounts_Error_OpeningDateRequired"]);
        }

        if (!balanceOk || Input.OpeningDate is null)
        {
            return Page();
        }

        try
        {
            await accounts.UpdateAsync(id, new CashAccountCommand(
                Input.Name, OpeningBalance, Input.OpeningDate.Value, Input.IsActive), ct);
        }
        catch (CashAccountException ex)
        {
            if (ex.Code == CashAccountErrorCode.NotFound)
            {
                return NotFound();
            }

            ModelState.AddModelError(string.Empty, Text(ex.Code));
            return Page();
        }

        TempData["StatusMessage"] = L["CashAccounts_Updated"].Value;
        return RedirectToPage("/Ledger/CashAccounts/Index");
    }

    private decimal OpeningBalance { get; set; }

    private bool TryReadOpeningBalance()
    {
        if (!MoneyText.TryParse(Input.OpeningBalanceText, out var balance))
        {
            ModelState.AddModelError(
                string.Empty,
                string.IsNullOrWhiteSpace(Input.OpeningBalanceText)
                    ? L["CashAccounts_Error_OpeningBalanceRequired"]
                    : L["CashAccounts_Error_OpeningBalanceInvalid"]);
            return false;
        }

        if (MoneyText.DecimalPlaces(balance) > 2)
        {
            ModelState.AddModelError(string.Empty, L["CashAccounts_Error_OpeningBalanceDecimals"]);
            return false;
        }

        OpeningBalance = balance;
        return true;
    }

    private string Text(CashAccountErrorCode code) => code switch
    {
        CashAccountErrorCode.NameRequired => L["Error_NameRequired"],
        CashAccountErrorCode.NameTooLong => L["Error_NameTooLong"],
        CashAccountErrorCode.OpeningDateRequired => L["CashAccounts_Error_OpeningDateRequired"],
        _ => L["Error_NameDuplicate"],
    };
}
