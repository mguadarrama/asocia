using Asocia.Core.Ledger;
using Asocia.Web.Auth;
using Asocia.Web.Pages.Fees;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger.CashAccounts;

// Alta de una caja de efectivo. El formato del saldo se valida aqui; el
// nombre unico y la fecha obligatoria los valida tambien el servicio.
[Authorize(Policy = Policies.Treasury)]
public sealed class CreateModel(
    ICashAccountService accounts,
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
            await accounts.CreateAsync(new CashAccountCommand(
                Input.Name, OpeningBalance, Input.OpeningDate.Value, Input.IsActive), ct);
        }
        catch (CashAccountException ex)
        {
            ModelState.AddModelError(string.Empty, Text(ex.Code));
            return Page();
        }

        TempData["StatusMessage"] = L["CashAccounts_Created"].Value;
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
