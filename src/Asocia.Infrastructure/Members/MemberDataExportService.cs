using Asocia.Core.Email;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Members;

// Monta la respuesta de "Mis datos". Reutiliza el calculo del estado de una
// cuota (FeeChargeStatusCalculator) para que el socio vea lo mismo que en
// Mis cuotas. No filtra por OnlyRealMembers: una cuenta tecnica tambien
// tiene derecho a ver sus propios datos.
public sealed class MemberDataExportService(
    AsociaDbContext db,
    ICapitalContributionService capital,
    TimeProvider time,
    IAssociationSettingsProvider settings) : IMemberDataExportService
{
    public async Task<MemberDataProfile?> GetProfileAsync(
        int memberId, CancellationToken ct = default)
    {
        var member = await MembersQuery().FirstOrDefaultAsync(m => m.Id == memberId, ct);
        return member is null ? null : ToProfile(member, await CapitalAsync(member, ct));
    }

    public async Task<MemberDataExport?> ExportAsync(
        int memberId, CancellationToken ct = default)
    {
        var member = await MembersQuery().FirstOrDefaultAsync(m => m.Id == memberId, ct);
        if (member is null)
        {
            return null;
        }

        var today = await AssociationClock.TodayAsync(time, settings, ct);
        var charges = await ChargesAsync(memberId, today, ct);
        var history = await HistoryAsync(memberId, ct);
        var emails = await EmailsAsync(memberId, member.Email, ct);

        return new MemberDataExport(
            time.GetUtcNow().UtcDateTime,
            ToProfile(member, await CapitalAsync(member, ct)),
            charges,
            history,
            emails);
    }

    private IQueryable<Member> MembersQuery() =>
        db.Members
            .AsNoTracking()
            .Include(m => m.Roles)
            .Include(m => m.RecurringFeeType);

    private static MemberDataProfile ToProfile(Member member, MemberDataCapital? capital) => new(
        member.Id,
        member.MemberNumber,
        member.FirstName,
        member.LastName,
        member.Alias,
        member.Email,
        member.Phone,
        member.NationalId,
        member.CoHolderName,
        member.Notes,
        member.PreferredCulture,
        member.JoinedOn,
        member.LeftOn,
        member.LeaveReason,
        [.. member.Roles.Select(r => r.Role).OrderBy(r => r)],
        member.LastLoginAtUtc,
        member.IsSystemAccount,
        member.RecurringFeeType?.Name,
        // La cuota efectiva: la propia del socio o la del tipo, igual que
        // EffectiveRecurringFeeAmount del directorio.
        member.RecurringFeeTypeId is null
            ? null
            : member.RecurringFeeAmount ?? member.RecurringFeeType?.DefaultAmount,
        capital);

    // El capital social solo existe en cooperativas, y una cuenta tecnica
    // (el administrador que no es socio) no tiene ninguno. No se pide a la
    // API de capital: "Mis datos" debe funcionar tambien sin el modulo.
    private async Task<MemberDataCapital?> CapitalAsync(
        Member member, CancellationToken ct)
    {
        if (member.IsSystemAccount || !await capital.IsEnabledAsync(ct))
        {
            return null;
        }

        var data = await capital.GetMemberCapitalAsync(member.Id, ct);
        return data is null
            ? null
            : new MemberDataCapital(
                data.Balance,
                [.. data.Entries.Select(e => new MemberDataCapitalEntry(
                    e.EntryDate, e.Amount, e.Concept))]);
    }

    private async Task<IReadOnlyList<MemberDataCharge>> ChargesAsync(
        int memberId, DateOnly today, CancellationToken ct)
    {
        var charges = await db.FeeCharges
            .AsNoTracking()
            .Where(c => c.MemberId == memberId)
            .Include(c => c.FeeType)
            .Include(c => c.Payments)
            .OrderBy(c => c.DueDate)
            .ThenBy(c => c.Id)
            .ToListAsync(ct);

        return
        [
            .. charges.Select(charge =>
            {
                var payments = charge.Payments
                    .OrderBy(p => p.PaidOn)
                    .ThenBy(p => p.Id)
                    .Select(p => new MemberDataPayment(p.Amount, p.PaidOn, p.Method, p.Notes))
                    .ToList();
                var state = FeeChargeStatusCalculator.Compute(charge, charge.Payments, today);

                return new MemberDataCharge(
                    charge.Id,
                    charge.Concept,
                    charge.FeeType?.Name ?? "",
                    charge.PeriodStart,
                    charge.PeriodEnd,
                    charge.Amount,
                    charge.DueDate,
                    state.Status,
                    state.PendingAmount,
                    charge.CancelledAtUtc,
                    charge.CancelReason,
                    payments);
            }),
        ];
    }

    private async Task<IReadOnlyList<MemberDataHistory>> HistoryAsync(
        int memberId, CancellationToken ct)
    {
        var rows = await db.MemberHistoryEntries
            .AsNoTracking()
            .Where(h => h.MemberId == memberId)
            .OrderByDescending(h => h.OccurredAtUtc)
            .ThenByDescending(h => h.Id)
            .ToListAsync(ct);

        var actorIds = rows
            .Where(h => h.ByMemberId.HasValue)
            .Select(h => h.ByMemberId!.Value)
            .Distinct()
            .ToList();

        var rolesByActor = actorIds.Count == 0
            ? new Dictionary<int, IReadOnlyList<AppRole>>()
            : (await db.MemberRoles
                    .AsNoTracking()
                    .Where(r => actorIds.Contains(r.MemberId))
                    .ToListAsync(ct))
                .GroupBy(r => r.MemberId)
                .ToDictionary(
                    group => group.Key,
                    group => (IReadOnlyList<AppRole>)[.. group.Select(r => r.Role).OrderBy(r => r)]);

        return
        [
            .. rows.Select(h => new MemberDataHistory(
                h.Kind,
                h.OccurredAtUtc,
                h.ByMemberId is { } actorId && rolesByActor.TryGetValue(actorId, out var roles)
                    ? roles
                    : [],
                h.Details)),
        ];
    }

    // Los emails van ligados a la ficha al encolarlos (OutboxMessage.MemberId);
    // las filas antiguas se reconocen por la direccion actual.
    private async Task<IReadOnlyList<MemberDataEmail>> EmailsAsync(
        int memberId, string? email, CancellationToken ct) =>
        await db.OutboxMessages
            .AsNoTracking()
            .Where(m => m.MemberId == memberId || (email != null && m.ToAddress == email))
            .OrderByDescending(m => m.CreatedAtUtc)
            .ThenByDescending(m => m.Id)
            .Select(m => new MemberDataEmail(m.CreatedAtUtc, m.SentAtUtc, m.Subject, m.Status))
            .ToListAsync(ct);
}
