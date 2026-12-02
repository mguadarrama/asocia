using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Settings;

// Ajustes → Roles: los cargos de los socios y, aparte, las cuentas técnicas
// (personas que administran la aplicación sin ser socias). Una cuenta
// técnica solo puede tener el rol Admin y no ocupa número de socio.
[Authorize(Policy = Policies.Admin)]
public sealed class RolesModel(
    IRoleAssignmentService roles,
    ISystemAccountManagementService accounts,
    ICurrentMember current,
    LocalTime clock,
    IStringLocalizer<SettingsText> localizer) : PageModel
{
    public IStringLocalizer<SettingsText> L => localizer;

    [BindProperty(SupportsGet = true)]
    public string? Q { get; set; }

    [BindProperty]
    public int MemberId { get; set; }

    [BindProperty]
    public List<string> SelectedRoles { get; set; } = [];

    [BindProperty]
    public SystemAccountInput NewAccount { get; set; } = new();

    public IReadOnlyList<RoleHolderRow> Members { get; private set; } = [];

    // Solo las cuentas técnicas: nunca se mezclan con los socios.
    public IReadOnlyList<SystemAccountRow> SystemAccounts { get; private set; } = [];

    [TempData]
    public bool Saved { get; set; }

    [TempData]
    public string? SystemAccountMessage { get; set; }

    public sealed class SystemAccountInput
    {
        public string? FirstName { get; set; }

        public string? Email { get; set; }
    }

    public async Task OnGetAsync(CancellationToken ct) => await LoadAsync(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var wanted = SelectedRoles
            .Select(name => Enum.TryParse<AppRole>(name, out var role) ? role : (AppRole?)null)
            .Where(role => role.HasValue)
            .Select(role => role!.Value)
            .ToList();

        var outcome = await roles.SetRolesAsync(MemberId, wanted, current.MemberId, ct);
        switch (outcome)
        {
            case RoleAssignmentResult.SystemAccountOnlyAdmin:
                ModelState.AddModelError(string.Empty, localizer["Roles_SystemAccount_OnlyAdmin"]);
                await LoadAsync(ct);
                return Page();
            case RoleAssignmentResult.LastAdmin:
                ModelState.AddModelError(string.Empty, localizer["Roles_LastAdmin_Error"]);
                await LoadAsync(ct);
                return Page();
            case RoleAssignmentResult.MemberNotFound:
                ModelState.AddModelError(string.Empty, localizer["Roles_Member_NotFound"]);
                await LoadAsync(ct);
                return Page();
        }

        Saved = true;
        return RedirectToPage(new { q = Q });
    }

    public async Task<IActionResult> OnPostCreateSystemAccountAsync(CancellationToken ct)
    {
        var error = await accounts.CreateAsync(
            NewAccount.FirstName, NewAccount.Email, ct);
        if (error != SystemAccountError.None)
        {
            AddSystemAccountError(error);
            await LoadAsync(ct);
            return Page();
        }

        SystemAccountMessage = localizer["SystemAccounts_Created"];
        return RedirectToPage(new { q = Q });
    }

    public Task<IActionResult> OnPostDeactivateSystemAccountAsync(
        int id, CancellationToken ct) =>
        SetActiveAsync(id, active: false, ct);

    public Task<IActionResult> OnPostActivateSystemAccountAsync(
        int id, CancellationToken ct) =>
        SetActiveAsync(id, active: true, ct);

    public async Task<IActionResult> OnPostDeleteSystemAccountAsync(
        int id, CancellationToken ct)
    {
        var result = await accounts.DeleteAsync(id, current.MemberId, ct);
        if (result != SystemAccountError.None)
        {
            return await SystemAccountFailedAsync(result, ct);
        }

        SystemAccountMessage = localizer["SystemAccounts_Deleted"];
        return RedirectToPage(new { q = Q });
    }

    public string AccessText(DateTime? lastLoginAtUtc) =>
        lastLoginAtUtc is { } value
            ? DateText.Format(clock.ToLocal(value))
            : localizer["SystemAccounts_Never"];

    private async Task<IActionResult> SetActiveAsync(
        int id, bool active, CancellationToken ct)
    {
        var result = await accounts.SetActiveAsync(
            id, active, current.MemberId, ct);
        if (result != SystemAccountError.None)
        {
            return await SystemAccountFailedAsync(result, ct);
        }

        SystemAccountMessage = localizer[
            active ? "SystemAccounts_Activated" : "SystemAccounts_Deactivated"];
        return RedirectToPage(new { q = Q });
    }

    private async Task<IActionResult> SystemAccountFailedAsync(
        SystemAccountError error, CancellationToken ct)
    {
        AddSystemAccountError(error);
        await LoadAsync(ct);
        return Page();
    }

    private void AddSystemAccountError(SystemAccountError error)
    {
        var (key, text) = error switch
        {
            SystemAccountError.NameRequired => ("NewAccount.FirstName", "SystemAccounts_Error_Name"),
            SystemAccountError.NameTooLong => ("NewAccount.FirstName", "SystemAccounts_Error_NameTooLong"),
            SystemAccountError.EmailRequired => ("NewAccount.Email", "SystemAccounts_Error_EmailRequired"),
            SystemAccountError.InvalidEmail => ("NewAccount.Email", "SystemAccounts_Error_EmailInvalid"),
            SystemAccountError.EmailTaken => ("NewAccount.Email", "SystemAccounts_Error_EmailTaken"),
            SystemAccountError.OwnAccount => (string.Empty, "SystemAccounts_Error_Own"),
            SystemAccountError.LastAdmin => (string.Empty, "SystemAccounts_Error_LastAdmin"),
            SystemAccountError.HasLinkedData => (string.Empty, "SystemAccounts_Error_HasData"),
            SystemAccountError.NotFound => (string.Empty, "SystemAccounts_Error_NotFound"),
            SystemAccountError.NotSystemAccount => (string.Empty, "SystemAccounts_Error_NotSystemAccount"),
            _ => (string.Empty, "SystemAccounts_Error_Unexpected"),
        };
        ModelState.AddModelError(key, localizer[text]);
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Members = await roles.ListRoleHoldersAsync(Q, ct);
        SystemAccounts = await roles.ListSystemAccountsAsync(current.MemberId, ct);
    }
}
