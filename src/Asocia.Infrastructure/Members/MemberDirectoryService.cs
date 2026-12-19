using Asocia.Core.Email;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Members;

// Lecturas de las páginas de socios. Devuelve records de lectura (nunca
// entidades con seguimiento) y concentra los filtros, el orden natural de
// alias y la paginación para que la API use exactamente lo mismo.
public sealed class MemberDirectoryService(
    AsociaDbContext db,
    TimeProvider time,
    IAssociationSettingsProvider settings,
    SystemAccountManager systemAccounts) : IMemberDirectoryService
{
    public async Task<MemberListPage> ListAsync(
        MemberListQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var status = NormalizeStatus(query.Status);
        var pageSize = Math.Max(1, query.PageSize);
        var filtered = ApplyFilters(query.Search, status);

        var totalCount = await filtered.CountAsync(ct);
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
        var pageNumber = Math.Clamp(query.Page, 1, totalPages);

        // SQLite ordena como texto («10/1» antes que «2/1»): se cargan los
        // Id, Alias y nombres del filtro, se ordena en memoria con orden
        // natural (dígitos como números, sin alias al final y luego por
        // nombre) y se pagina después.
        var keys = await filtered
            .Select(m => new MemberKey(m.Id, m.Alias, m.FirstName, m.LastName, m.LeftOn))
            .ToListAsync(ct);

        // Con el filtro «De baja» manda la fecha de baja, de la más
        // reciente a la más antigua; después, el orden normal.
        var pageIds = (status == MemberListStatus.Left
                ? keys.OrderByDescending(k => k.LeftOn)
                : keys.OrderBy(k => k.Alias is null))
            .ThenBy(k => k.Alias is null)
            .ThenBy(k => k.Alias, NaturalStringComparer.Instance)
            .ThenBy(k => k.FirstName, StringComparer.Ordinal)
            .ThenBy(k => k.LastName, StringComparer.Ordinal)
            .ThenBy(k => k.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(k => k.Id)
            .ToList();

        var page = await Summaries(db.Members.AsNoTracking().Where(m => pageIds.Contains(m.Id)))
            .ToListAsync(ct);
        var position = pageIds
            .Select((id, index) => (id, index))
            .ToDictionary(p => p.id, p => p.index);

        return new MemberListPage(
            page.OrderBy(m => position[m.Id]).ToList(),
            totalCount,
            pageNumber,
            totalPages,
            status);
    }

    public async Task<IReadOnlyList<MemberExportRow>> ExportAsync(
        MemberListQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var status = NormalizeStatus(query.Status);
        var rows = await ApplyFilters(query.Search, status)
            .OrderBy(m => m.MemberNumber)
            .Select(m => new MemberExportRow
            {
                MemberId = m.Id,
                MemberNumber = m.MemberNumber,
                FirstName = m.FirstName,
                LastName = m.LastName,
                Email = m.Email,
                Phone = m.Phone,
                NationalId = m.NationalId,
                JoinedOn = m.JoinedOn,
                LeftOn = m.LeftOn,
                Alias = m.Alias,
                CoHolderName = m.CoHolderName,
                Notes = m.Notes,
            })
            .ToListAsync(ct);

        // Solo las cooperativas llevan el saldo de capital en el CSV.
        if ((await settings.GetAsync(ct)).EntityKind != EntityKind.Cooperative)
        {
            return rows;
        }

        var balances = await db.CapitalContributions
            .AsNoTracking()
            .GroupBy(c => c.MemberId)
            .Select(group => new { MemberId = group.Key, Balance = group.Sum(c => c.Amount) })
            .ToDictionaryAsync(row => row.MemberId, row => row.Balance, ct);

        return
        [
            .. rows.Select(row => row with
            {
                CapitalBalance = balances.TryGetValue(row.MemberId, out var balance) ? balance : 0m,
            }),
        ];
    }

    public async Task<MemberDetails?> GetDetailsAsync(
        int memberId, CancellationToken ct = default)
    {
        var member = await FindRealMemberAsync(memberId, ct);
        if (member is null)
        {
            return null;
        }

        var historyRows = await db.MemberHistoryEntries
            .AsNoTracking()
            .Where(h => h.MemberId == memberId)
            .OrderByDescending(h => h.OccurredAtUtc)
            .ThenByDescending(h => h.Id)
            .ToListAsync(ct);

        var history = historyRows
            .Select(h => new MemberHistoryItem(h.Kind, h.OccurredAtUtc, h.ByMemberId, h.Details))
            .ToList();

        var actorIds = history
            .Where(h => h.ByMemberId.HasValue)
            .Select(h => h.ByMemberId!.Value)
            .Distinct()
            .ToList();

        var actorNames = actorIds.Count == 0
            ? new Dictionary<int, string>()
            : await db.Members
                .AsNoTracking()
                .Where(m => actorIds.Contains(m.Id))
                .Select(m => new { m.Id, m.FirstName, m.LastName })
                .ToDictionaryAsync(m => m.Id, m => $"{m.FirstName} {m.LastName}".Trim(), ct);

        var retentionYears = (await settings.GetAsync(ct)).AnonymizeAfterYears;
        var today = await TodayAsync(ct);

        var hasPendingCharges = !member.IsActive
            && member.AnonymizedAtUtc is null
            && await db.FeeCharges.AnyAsync(
                c => c.MemberId == memberId
                    && c.CancelledAtUtc == null
                    && (c.Payments.Sum(p => (decimal?)p.Amount) ?? 0m) < c.Amount,
                ct);

        var invitation = await db.OutboxMessages
            .AsNoTracking()
            .Where(m => m.Category == MemberEmailCategories.Invitation
                && (m.MemberId == memberId
                    || (member.Email != null && m.ToAddress == member.Email)))
            .OrderByDescending(m => m.CreatedAtUtc)
            .ThenByDescending(m => m.Id)
            .Select(m => new { m.Status, m.CreatedAtUtc, m.SentAtUtc })
            .FirstOrDefaultAsync(ct);

        return new MemberDetails(
            member,
            history,
            actorNames,
            hasPendingCharges,
            MemberRetention.HasElapsed(member.LeftOn, today, retentionYears),
            await systemAccounts.CanConvertAsync(memberId, ct),
            await db.MemberRoles.AnyAsync(
                r => r.MemberId == memberId
                    && (r.Role == AppRole.Treasurer
                        || r.Role == AppRole.Secretary
                        || r.Role == AppRole.President
                        || r.Role == AppRole.Admin),
                ct),
            invitation is null
                ? MemberInvitationStatus.None
                : invitation.Status switch
                {
                    OutboxStatus.Sent => MemberInvitationStatus.Sent,
                    OutboxStatus.Failed => MemberInvitationStatus.Failed,
                    _ => MemberInvitationStatus.Pending,
                },
            invitation is null ? null : invitation.SentAtUtc ?? invitation.CreatedAtUtc);
    }

    public async Task<MemberCreateForm> GetCreateFormAsync(CancellationToken ct = default)
    {
        var max = await db.Members.MaxAsync(m => (int?)m.MemberNumber, ct);
        return new MemberCreateForm(
            (max ?? 0) + 1,
            await TodayAsync(ct),
            await MonthlyFeeTypesAsync(ct));
    }

    public async Task<MemberEditForm?> GetEditFormAsync(
        int memberId, bool actorIsBoard, CancellationToken ct = default)
    {
        var member = await FindRealMemberAsync(memberId, ct);
        if (member is null)
        {
            return null;
        }

        // Un cargo de la Junta siempre puede cambiar el email; el resto,
        // solo si la ficha no tiene ningún cargo.
        var canEditEmail = actorIsBoard
            || !await db.MemberRoles.AnyAsync(r => r.MemberId == memberId, ct);

        return new MemberEditForm(
            member,
            canEditEmail,
            await TodayAsync(ct),
            await MonthlyFeeTypesAsync(ct));
    }

    public async Task<MemberLeaveForm?> GetLeaveFormAsync(
        int memberId, DateOnly? leftOn = null, CancellationToken ct = default)
    {
        var member = await FindRealMemberAsync(memberId, ct);
        if (member is null)
        {
            return null;
        }

        var effectiveLeftOn = leftOn ?? await TodayAsync(ct);
        var leaveMonth = new DateOnly(effectiveLeftOn.Year, effectiveLeftOn.Month, 1);
        var chargesToCancel = await db.FeeCharges.CountAsync(
            c => c.MemberId == memberId
                && c.IsRecurring
                && c.CancelledAtUtc == null
                && c.PeriodStart != null
                && c.PeriodStart > leaveMonth
                && !c.Payments.Any(),
            ct);

        return new MemberLeaveForm(member, effectiveLeftOn, chargesToCancel);
    }

    public async Task<MemberRejoinForm?> GetRejoinFormAsync(
        int memberId, CancellationToken ct = default)
    {
        var member = await FindRealMemberAsync(memberId, ct);
        return member is null ? null : new MemberRejoinForm(member, await TodayAsync(ct));
    }

    public async Task<MemberSummary?> GetMemberAsync(
        int memberId, CancellationToken ct = default) =>
        await FindRealMemberAsync(memberId, ct);

    private async Task<MemberSummary?> FindRealMemberAsync(
        int memberId, CancellationToken ct) =>
        await Summaries(db.Members.AsNoTracking().OnlyRealMembers())
            .FirstOrDefaultAsync(m => m.Id == memberId, ct);

    private IQueryable<Member> ApplyFilters(string? search, MemberListStatus status)
    {
        // Lista y exportación: solo socios reales, en cualquier filtro.
        var query = db.Members.AsNoTracking().OnlyRealMembers();

        query = status switch
        {
            MemberListStatus.Left => query.Where(m => m.LeftOn != null),
            MemberListStatus.All => query,
            MemberListStatus.NeverLoggedIn =>
                query.Where(m => m.LeftOn == null && m.LastLoginAtUtc == null),
            MemberListStatus.NoEmail =>
                query.Where(m => m.LeftOn == null && m.Email == null),
            _ => query.Where(m => m.LeftOn == null),
        };

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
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

    private async Task<IReadOnlyList<MemberFeeTypeOption>> MonthlyFeeTypesAsync(
        CancellationToken ct) =>
        await db.FeeTypes.AsNoTracking()
            .Where(t => t.IsActive && t.Kind == FeeKind.Periodic && t.Period == FeePeriod.Monthly)
            .OrderBy(t => t.Name)
            .Select(t => new MemberFeeTypeOption(t.Id, t.Name))
            .ToListAsync(ct);

    private static IQueryable<MemberSummary> Summaries(IQueryable<Member> members) =>
        members.Select(m => new MemberSummary
        {
            Id = m.Id,
            MemberNumber = m.MemberNumber,
            FirstName = m.FirstName,
            LastName = m.LastName,
            Email = m.Email,
            Phone = m.Phone,
            NationalId = m.NationalId,
            Alias = m.Alias,
            CoHolderName = m.CoHolderName,
            Notes = m.Notes,
            JoinedOn = m.JoinedOn,
            LeftOn = m.LeftOn,
            LeaveReason = m.LeaveReason,
            RecurringFeeTypeId = m.RecurringFeeTypeId,
            RecurringFeeTypeName = m.RecurringFeeType == null ? null : m.RecurringFeeType.Name,
            RecurringFeeAmount = m.RecurringFeeAmount,
            RecurringFeeTypeDefaultAmount = m.RecurringFeeType == null
                ? null
                : m.RecurringFeeType.DefaultAmount,
            InvitedAtUtc = m.InvitedAtUtc,
            LastLoginAtUtc = m.LastLoginAtUtc,
            AnonymizedAtUtc = m.AnonymizedAtUtc,
            IsSystemAccount = m.IsSystemAccount,
        });

    private static MemberListStatus NormalizeStatus(string? status) => status switch
    {
        "left" => MemberListStatus.Left,
        "all" => MemberListStatus.All,
        "never" => MemberListStatus.NeverLoggedIn,
        "noemail" => MemberListStatus.NoEmail,
        _ => MemberListStatus.Active,
    };

    private Task<DateOnly> TodayAsync(CancellationToken ct) =>
        AssociationClock.TodayAsync(time, settings, ct);

    private sealed record MemberKey(
        int Id, string? Alias, string FirstName, string LastName, DateOnly? LeftOn);
}
