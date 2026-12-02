using Asocia.Core.Members;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Members;

[Authorize(Policy = Policies.Board)]
public sealed class IndexModel(
    IMemberDirectoryService directory,
    TimeProvider timeProvider,
    IAuthorizationService authorization,
    IMemberInvitationService invitations,
    IStringLocalizer<MembersText> text) : PageModel
{
    public const int PageSize = 50;

    public const string StatusNever = "never";

    public const string StatusNoEmail = "noemail";

    [BindProperty(SupportsGet = true)]
    public string? Q { get; set; }

    // active (por defecto), left, all, never (activos que no han entrado
    // nunca) o noemail (activos sin email).
    [BindProperty(SupportsGet = true)]
    public string Status { get; set; } = "active";

    [BindProperty(Name = "page", SupportsGet = true)]
    public int PageNumber { get; set; } = 1;

    public List<MemberSummary> Members { get; private set; } = [];

    public int TotalCount { get; private set; }

    public int TotalPages { get; private set; }

    // La columna «Baja» solo tiene sentido al mirar socios de baja o todos.
    public bool ShowLeaveColumn { get; private set; }

    public string? InviteResultMessage { get; private set; }

    public IStringLocalizer<MembersText> Text => text;

    public async Task OnGetAsync(CancellationToken ct)
    {
        var page = await directory.ListAsync(
            new MemberListQuery(Q, Status, PageNumber, PageSize), ct);
        Members = [.. page.Items];
        TotalCount = page.TotalCount;
        TotalPages = page.TotalPages;
        PageNumber = page.PageNumber;
        ShowLeaveColumn = page.Status is MemberListStatus.Left or MemberListStatus.All;
    }

    // Invitar a todos los del filtro «No han entrado nunca». Pide el mismo
    // permiso que editar (Secretary) y solo actúa con ese filtro.
    public async Task<IActionResult> OnPostInviteAllAsync(CancellationToken ct)
    {
        if (!(await authorization.AuthorizeAsync(User, Policies.Secretary)).Succeeded)
        {
            return Forbid();
        }

        if (Status != StatusNever)
        {
            return RedirectToPage(new { Q, Status });
        }

        var sent = await invitations.InviteNeverLoggedInAsync(ct);

        await OnGetAsync(ct);
        InviteResultMessage = string.Format(text["InviteAll_Result"], sent);
        return Page();
    }

    // La exportacion exige Secretary aunque la lista se vea con Board.
    public async Task<IActionResult> OnGetExportAsync(CancellationToken ct)
    {
        if (!(await authorization.AuthorizeAsync(User, Policies.Secretary)).Succeeded)
        {
            return Forbid();
        }

        var rows = await directory.ExportAsync(
            new MemberListQuery(Q, Status, 1, PageSize), ct);
        // El servicio ya excluye las cuentas técnicas: la exportación es
        // exactamente el registro de socios.
        var bytes = MemberCsvExporter.Export(rows);
        return File(bytes, "text/csv; charset=utf-8", "socios.csv");
    }

    // Ejemplo inventado con el formato de importacion.
    public async Task<IActionResult> OnGetSampleAsync()
    {
        if (!(await authorization.AuthorizeAsync(User, Policies.Secretary)).Succeeded)
        {
            return Forbid();
        }

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var bytes = MemberCsvExporter.Export(
        [
            new MemberExportRow
            {
                MemberNumber = 1,
                FirstName = "Júlia",
                LastName = "Ferrer Casals",
                Email = "socia1@example.org",
                Phone = "600111222",
                NationalId = "00000001R",
                JoinedOn = today,
            },
            new MemberExportRow
            {
                MemberNumber = 2,
                FirstName = "Pau",
                LastName = "Vidal Rius",
                Email = "soci2@example.org",
                JoinedOn = today,
            },
        ]);
        return File(bytes, "text/csv; charset=utf-8", "socios-ejemplo.csv");
    }
}
