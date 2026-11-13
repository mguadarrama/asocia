using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Members;

[Authorize(Policy = Policies.Board)]
public sealed class IndexModel(
    AsociaDbContext db,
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

    public List<Member> Members { get; private set; } = [];

    public int TotalCount { get; private set; }

    public int TotalPages { get; private set; }

    public string? InviteResultMessage { get; private set; }

    public IStringLocalizer<MembersText> Text => text;

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (PageNumber < 1)
        {
            PageNumber = 1;
        }

        var query = ApplyFilters();
        TotalCount = await query.CountAsync(ct);
        TotalPages = Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
        if (PageNumber > TotalPages)
        {
            PageNumber = TotalPages;
        }

        Members = await query
            .OrderBy(m => m.Alias == null)
            .ThenBy(m => m.Alias)
            .ThenBy(m => m.FirstName)
            .ThenBy(m => m.LastName)
            .Skip((PageNumber - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(ct);
    }

    // Invitar a todos los del filtro «No han entrado nunca». Pide el mismo
    // permiso que editar (Secretary) y solo actúa con ese filtro.
    public async Task<IActionResult> OnPostInviteAllAsync(CancellationToken ct)
    {
        if (!(await authorization.AuthorizeAsync(User, Policies.Secretary)).Succeeded)
        {
            return Forbid();
        }

        if (NormalizedStatus() != StatusNever)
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

        var members = await ApplyFilters().OrderBy(m => m.MemberNumber).ToListAsync(ct);
        var bytes = MemberCsvExporter.Export(members);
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
            new Member
            {
                MemberNumber = 1,
                FirstName = "Júlia",
                LastName = "Ferrer Casals",
                Email = "socia1@example.org",
                Phone = "600111222",
                NationalId = "00000001R",
                BirthDate = new DateOnly(1985, 5, 12),
                Address = "Carrer Major 1, 08001 Barcelona",
                JoinedOn = today,
            },
            new Member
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

    private IQueryable<Member> ApplyFilters()
    {
        var query = db.Members.AsNoTracking().AsQueryable();

        query = NormalizedStatus() switch
        {
            "left" => query.Where(m => m.LeftOn != null),
            "all" => query,
            StatusNever => query.Where(m => m.LeftOn == null && m.LastLoginAtUtc == null),
            StatusNoEmail => query.Where(m => m.LeftOn == null && m.Email == null),
            _ => query.Where(m => m.LeftOn == null),
        };

        if (!string.IsNullOrWhiteSpace(Q))
        {
            var term = Q.Trim();
            var lower = term.ToLowerInvariant();
            query = int.TryParse(term, out var number)
                ? query.Where(m =>
                    m.MemberNumber == number
                    || m.FirstName.Contains(term)
                    || m.LastName.Contains(term)
                    || (m.Alias != null && m.Alias.Contains(term))
                    || (m.CoHolderName != null && m.CoHolderName.Contains(term))
                    || (m.Email != null && m.Email.Contains(lower)))
                : query.Where(m =>
                    m.FirstName.Contains(term)
                    || m.LastName.Contains(term)
                    || (m.Alias != null && m.Alias.Contains(term))
                    || (m.CoHolderName != null && m.CoHolderName.Contains(term))
                    || (m.Email != null && m.Email.Contains(lower)));
        }

        return query;
    }

    private string NormalizedStatus() => Status switch
    {
        "left" => "left",
        "all" => "all",
        StatusNever => StatusNever,
        StatusNoEmail => StatusNoEmail,
        _ => "active",
    };
}
