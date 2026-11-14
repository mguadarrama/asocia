using Asocia.Core.Members;
using Asocia.Infrastructure.Members;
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

    // La columna «Baja» solo tiene sentido al mirar socios de baja o todos.
    public bool ShowLeaveColumn { get; private set; }

    public string? InviteResultMessage { get; private set; }

    public IStringLocalizer<MembersText> Text => text;

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (PageNumber < 1)
        {
            PageNumber = 1;
        }

        var status = NormalizedStatus();
        ShowLeaveColumn = status is "left" or "all";
        var query = ApplyFilters();
        TotalCount = await query.CountAsync(ct);
        TotalPages = Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
        if (PageNumber > TotalPages)
        {
            PageNumber = TotalPages;
        }

        // SQLite ordena como texto («10/1» antes que «2/1»): se cargan los
        // Id, Alias y nombres del filtro, se ordena en memoria con orden
        // natural (dígitos como números, sin alias al final y luego por
        // nombre) y se pagina después. Rápido incluso con 500 socios.
        var keys = await query
            .Select(m => new MemberKey(m.Id, m.Alias, m.FirstName, m.LastName, m.LeftOn))
            .ToListAsync(ct);

        // Con el filtro «De baja» manda la fecha de baja, de la mas
        // reciente a la mas antigua; despues, el orden normal.
        var pageIds = (status == "left"
                ? keys.OrderByDescending(k => k.LeftOn)
                : keys.OrderBy(k => k.Alias is null))
            .ThenBy(k => k.Alias is null)
            .ThenBy(k => k.Alias, NaturalStringComparer.Instance)
            .ThenBy(k => k.FirstName, StringComparer.Ordinal)
            .ThenBy(k => k.LastName, StringComparer.Ordinal)
            .ThenBy(k => k.Id)
            .Skip((PageNumber - 1) * PageSize)
            .Take(PageSize)
            .Select(k => k.Id)
            .ToList();

        var page = await db.Members
            .AsNoTracking()
            .Where(m => pageIds.Contains(m.Id))
            .ToListAsync(ct);
        var position = pageIds
            .Select((id, index) => (id, index))
            .ToDictionary(p => p.id, p => p.index);
        Members = page.OrderBy(m => position[m.Id]).ToList();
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
        // ApplyFilters ya excluye las cuentas técnicas: la exportación es
        // exactamente el registro de socios.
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

    private sealed record MemberKey(
        int Id, string? Alias, string FirstName, string LastName, DateOnly? LeftOn);

    private IQueryable<Member> ApplyFilters()
    {
        // Lista y exportación: solo socios reales, en cualquier filtro.
        var query = db.Members.AsNoTracking().OnlyRealMembers();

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
