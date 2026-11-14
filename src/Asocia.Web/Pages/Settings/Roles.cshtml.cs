using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Settings;

// Ajustes → Roles: los cargos de los socios y, aparte, las cuentas técnicas
// (personas que administran la aplicación sin ser socias). Una cuenta
// técnica solo puede tener el rol Admin y no ocupa número de socio.
[Authorize(Policy = Policies.Admin)]
public sealed class RolesModel(
    AsociaDbContext db,
    IRoleAssignmentService roles,
    ICurrentMember current,
    LocalTime clock,
    TimeProvider timeProvider,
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

    public List<Row> Members { get; private set; } = [];

    // Solo las cuentas técnicas: nunca se mezclan con los socios.
    public List<SystemAccountRow> SystemAccounts { get; private set; } = [];

    [TempData]
    public bool Saved { get; set; }

    [TempData]
    public string? SystemAccountMessage { get; set; }

    public sealed class Row
    {
        public int MemberId { get; set; }

        public int? MemberNumber { get; set; }

        public string FullName { get; set; } = "";

        public string? Email { get; set; }

        public bool Treasurer { get; set; }

        public bool Secretary { get; set; }

        public bool President { get; set; }

        public bool Admin { get; set; }
    }

    public sealed record SystemAccountRow(
        int MemberId,
        string FullName,
        string? Email,
        DateTime? LastLoginAtUtc,
        bool IsActive,
        bool IsSelf);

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

        // Una cuenta técnica solo puede administrar: los cargos de la Junta
        // los tienen que ocupar socios.
        var target = await db.Members
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == MemberId, ct);
        if (target is { IsSystemAccount: true }
            && (wanted.Count != 1 || wanted[0] != AppRole.Admin))
        {
            ModelState.AddModelError(string.Empty, localizer["Roles_SystemAccount_OnlyAdmin"]);
            await LoadAsync(ct);
            return Page();
        }

        var outcome = await roles.SetRolesAsync(MemberId, wanted, current.MemberId, ct);
        if (outcome == RoleAssignmentResult.LastAdmin)
        {
            ModelState.AddModelError(string.Empty, localizer["Roles_LastAdmin_Error"]);
            await LoadAsync(ct);
            return Page();
        }

        if (outcome == RoleAssignmentResult.MemberNotFound)
        {
            ModelState.AddModelError(string.Empty, localizer["Roles_Member_NotFound"]);
            await LoadAsync(ct);
            return Page();
        }

        Saved = true;
        return RedirectToPage(new { q = Q });
    }

    public async Task<IActionResult> OnPostCreateSystemAccountAsync(CancellationToken ct)
    {
        var (_, error) = await SystemAccountService.CreateAsync(
            db, timeProvider, NewAccount.FirstName, NewAccount.Email, ct);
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
        var result = await SystemAccountService.DeleteAsync(db, id, current.MemberId, ct);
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
        var result = await SystemAccountService.SetActiveAsync(
            db, timeProvider, id, active, current.MemberId, ct);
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
        Members = await LoadRoleHoldersAsync(Q, ct);
        var accounts = await db.Members
            .AsNoTracking()
            .OnlySystemAccounts()
            .OrderBy(m => m.FirstName)
            .ThenBy(m => m.LastName)
            .ThenBy(m => m.Id)
            .ToListAsync(ct);
        var self = current.MemberId;
        SystemAccounts = accounts
            .Select(m => new SystemAccountRow(
                m.Id,
                m.FullName,
                m.Email,
                m.LastLoginAtUtc,
                m.IsActive,
                m.Id == self))
            .ToList();
    }

    private async Task<List<Row>> LoadRoleHoldersAsync(string? query, CancellationToken ct)
    {
        var term = query?.Trim();
        var members = db.Members
            .AsNoTracking()
            .OnlyRealMembers()
            .Include(m => m.Roles)
            .Where(m => m.LeftOn == null);

        if (!string.IsNullOrEmpty(term))
        {
            var number = int.TryParse(term, out var parsed) ? parsed : (int?)null;
            var pattern = LikePattern(term);
            members = members.Where(m =>
                EF.Functions.Like(m.FirstName + " " + m.LastName, pattern, "\\")
                || (m.Email != null && EF.Functions.Like(m.Email, pattern, "\\"))
                || (number != null && m.MemberNumber == number));
        }
        else
        {
            members = members.Where(m => m.Roles.Any());
        }

        return await members
            .OrderBy(m => m.LastName)
            .ThenBy(m => m.FirstName)
            .Select(m => new Row
            {
                MemberId = m.Id,
                MemberNumber = m.MemberNumber,
                FullName = m.FirstName + " " + m.LastName,
                Email = m.Email,
                Treasurer = m.Roles.Any(r => r.Role == AppRole.Treasurer),
                Secretary = m.Roles.Any(r => r.Role == AppRole.Secretary),
                President = m.Roles.Any(r => r.Role == AppRole.President),
                Admin = m.Roles.Any(r => r.Role == AppRole.Admin),
            })
            .ToListAsync(ct);
    }

    // LIKE de SQLite no distingue mayúsculas en ASCII. Se escapan los
    // comodines para que busquen su propio carácter.
    private static string LikePattern(string term) =>
        "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}
