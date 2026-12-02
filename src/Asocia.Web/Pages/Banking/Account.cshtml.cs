using Asocia.Core.Banking;
using Asocia.Web.Auth;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Banking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Banking;

// Ficha de una cuenta: aqui el IBAN sale completo; en las listas va enmascarado.
[Authorize(Policy = Policies.Treasury)]
public sealed class AccountModel(
    IBankAccountService accounts,
    LocalTime clock,
    IStringLocalizer<BankingText> localizer) : PageModel
{
    public IStringLocalizer<BankingText> L => localizer;

    public LocalTime Clock => clock;

    public BankAccountDetails? Account { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken cancellationToken)
    {
        Account = await accounts.GetAsync(id, cancellationToken);
        return Account is null ? NotFound() : Page();
    }
}
