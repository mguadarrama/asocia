using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Navigation;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Web.Pages.Settings;

// Candidatos a anonimizar: exsocios sin anonimizar cuya baja es anterior
// al plazo configurado. Compartido por la página de Privacidad y por el
// contador del menú, para que los dos usen exactamente el mismo criterio.
public static class PrivacyCandidates
{
    public static DateOnly Cutoff(DateOnly today, int years) => today.AddYears(-years);

    public static IQueryable<Member> Query(AsociaDbContext db, DateOnly today, int years)
    {
        var cutoff = Cutoff(today, years);
        return db.Members
            .AsNoTracking()
            .OnlyRealMembers()
            .Where(m => m.AnonymizedAtUtc == null
                && m.LeftOn != null
                && m.LeftOn < cutoff);
    }

    public static async Task<List<Member>> LoadAsync(
        AsociaDbContext db,
        int? years,
        DateOnly today,
        CancellationToken ct = default)
    {
        if (years is not { } value || value <= 0)
        {
            return [];
        }

        return await Query(db, today, value)
            .OrderBy(m => m.LeftOn)
            .ThenBy(m => m.MemberNumber)
            .ToListAsync(ct);
    }
}

// Número de candidatos para la entrada «Privacidad» del menú. Solo lo
// consulta un administrador (la entrada exige Policies.Admin).
public sealed class PrivacyCandidatesBadge(
    AsociaDbContext db,
    IAssociationSettingsProvider settings,
    TimeProvider time) : INavigationBadge
{
    public async Task<int?> GetCountAsync(HttpContext context, CancellationToken cancellationToken)
    {
        _ = context;
        var association = await settings.GetAsync(cancellationToken);
        if (association.AnonymizeAfterYears is not { } years || years <= 0)
        {
            return null;
        }

        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        return await PrivacyCandidates
            .Query(db, today, years)
            .CountAsync(cancellationToken);
    }
}
