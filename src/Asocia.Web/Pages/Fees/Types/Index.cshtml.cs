using Asocia.Core.Fees;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Types;

[Authorize(Policy = Policies.Treasury)]
public sealed class IndexModel(IFeeTypeService types, IStringLocalizer<FeesText> localizer) : PageModel
{
    public IStringLocalizer<FeesText> L => localizer;

    public bool ShowAll { get; private set; }

    public List<FeeTypeSummary> FeeTypes { get; private set; } = [];

    // Socios activos sin cuota mensual, para el botón de asignación masiva
    // de cada tipo mensual.
    public int ActiveMembersWithoutFee { get; private set; }

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task OnGetAsync(string? show, CancellationToken cancellationToken)
    {
        ShowAll = IsShowAll(show);
        await LoadAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostToggleActiveAsync(int id, string? show, CancellationToken cancellationToken)
    {
        await types.ToggleActiveAsync(id, cancellationToken);
        return RedirectToPage(new { show = IsShowAll(show) ? "all" : (string?)null });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, string? show, CancellationToken cancellationToken)
    {
        try
        {
            await types.DeleteAsync(id, cancellationToken);
        }
        catch (FeeValidationException ex) when (ex.Code == FeeRuleCode.TypeHasCharges)
        {
            ShowAll = IsShowAll(show);
            await LoadAsync(cancellationToken);
            ModelState.AddModelError(
                string.Empty, FeeValidationMessages.For(L, FeeRuleCode.TypeHasCharges));
            return Page();
        }

        return RedirectToPage(new { show = IsShowAll(show) ? "all" : (string?)null });
    }

    // Asigna este tipo mensual a todos los socios activos sin cuota mensual
    // y genera sus meses. Es idempotente: solo toca a los que no tienen.
    public async Task<IActionResult> OnPostAssignAsync(int id, string? show, CancellationToken cancellationToken)
    {
        try
        {
            var result = await types.AssignToActiveMembersAsync(id, cancellationToken);
            StatusMessage = string.Format(
                L["Types_Assign_Done"], result.Assigned, result.FeeTypeName);
        }
        catch (FeeValidationException)
        {
            // Tipo inexistente o que no es mensual: como antes, se vuelve a
            // la lista sin mensaje.
        }

        return RedirectToPage(new { show = IsShowAll(show) ? "all" : (string?)null });
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var list = await types.ListAsync(ShowAll, cancellationToken);
        FeeTypes = [.. list.Items];
        ActiveMembersWithoutFee = list.ActiveMembersWithoutFee;
    }

    private static bool IsShowAll(string? show) =>
        string.Equals(show, "all", StringComparison.OrdinalIgnoreCase);
}
