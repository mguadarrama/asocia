using Asocia.Core.Common;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Tests.Settings.UseCases;

namespace Asocia.Tests.Members.UseCases;

// Adaptadores falsos en memoria para probar los casos de uso de Members sin
// SQLite. Los roles viven en member.Roles, así que FakeMemberRoleRepository
// (Settings) puede compartir la misma lista de fichas. Los alias de pagador
// se guardan en PayerAliases (y también en member.PayerAliases) y reciben
// su id al guardar, como los demás fakes.
internal sealed class FakeMemberRepository : IMemberRepository
{
    private readonly FakeUnitOfWork? _unitOfWork;

    private int _nextId = 1000;

    private int _nextPayerAliasId = 70;

    public FakeMemberRepository(FakeUnitOfWork? unitOfWork = null)
    {
        _unitOfWork = unitOfWork;
        if (unitOfWork is not null)
        {
            unitOfWork.Saving += OnSaving;
        }
    }

    public List<Member> Members { get; } = [];

    public List<MemberPayerAlias> PayerAliases { get; } = [];

    public List<MemberPayerAlias> RemovedPayerAliases { get; } = [];

    public List<MemberHistoryEntry> History { get; } = [];

    public List<(int MemberId, DateTime UsedAtUtc, bool InTransaction)> RevokedMagicLinks { get; } = [];

    public List<int> DeletedPayerAliases { get; } = [];

    public List<Member> Removed { get; } = [];

    public HashSet<int> WithMemberData { get; } = [];

    public HashSet<int> WithLinkedData { get; } = [];

    public Member AddMember(
        int id,
        int? number = null,
        string? email = null,
        bool active = true,
        bool systemAccount = false,
        DateOnly? joinedOn = null,
        params AppRole[] roles)
    {
        var member = new Member
        {
            Id = id,
            MemberNumber = systemAccount ? null : number ?? id,
            FirstName = "Persona",
            LastName = $"Inventada {id}",
            Email = email ?? $"persona{id}@example.test",
            IsSystemAccount = systemAccount,
            JoinedOn = joinedOn ?? new DateOnly(2020, 1, 15),
            SecurityStamp = "sello-inicial",
            LeftOn = active ? null : new DateOnly(2026, 1, 1),
            LeaveReason = active ? null : LeaveReason.Voluntary,
        };
        foreach (var role in roles)
        {
            member.Roles.Add(new MemberRole { MemberId = id, Role = role, Member = member });
        }

        Members.Add(member);
        return member;
    }

    public Task<Member?> FindAsync(int memberId, CancellationToken ct = default) =>
        Task.FromResult(Members.FirstOrDefault(m => m.Id == memberId));

    public Task<Member?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
        Task.FromResult(Members.FirstOrDefault(m => m.Email == normalizedEmail));

    public Task<Member?> FindUntrackedAsync(int memberId, CancellationToken ct = default) =>
        Task.FromResult(Members.FirstOrDefault(m => m.Id == memberId) is { } member
            ? Copy(member)
            : null);

    public Task<Member?> FindWithRolesAsync(int memberId, CancellationToken ct = default) =>
        FindAsync(memberId, ct);

    public Task<Member?> FindWithRolesUntrackedAsync(int memberId, CancellationToken ct = default) =>
        FindUntrackedAsync(memberId, ct);

    public Task<Member?> FindActiveMemberWithRolesAsync(int memberId, CancellationToken ct = default) =>
        Task.FromResult(Members.SingleOrDefault(m => m.Id == memberId && m.LeftOn == null));

    public Task<Member?> FindRealMemberAsync(int memberId, CancellationToken ct = default) =>
        Task.FromResult(Members.FirstOrDefault(m => m.Id == memberId && !m.IsSystemAccount));

    public Task<bool> IsRealMemberAsync(int memberId, CancellationToken ct = default) =>
        Task.FromResult(Members.Any(m => m.Id == memberId && !m.IsSystemAccount));

    public Task<IReadOnlyList<Member>> ListActiveNeverLoggedInWithEmailAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Member>>(Members
            .Where(m => !m.IsSystemAccount && m.LeftOn == null && m.LastLoginAtUtc == null && m.Email != null)
            .OrderBy(m => m.MemberNumber)
            .ToList());

    public Task<IReadOnlyList<int>> ListRealMemberIdsActiveOnAsync(DateOnly date, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<int>>(Members
            .Where(m => !m.IsSystemAccount && m.JoinedOn <= date && (m.LeftOn == null || m.LeftOn > date))
            .Select(m => m.Id)
            .ToList());

    public Task<IReadOnlyList<Member>> ListRealMembersWithRecurringFeeAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Member>>(Members
            .Where(m => !m.IsSystemAccount && m.RecurringFeeTypeId != null)
            .ToList());

    public Task<IReadOnlyList<Member>> ListActiveRealMembersWithoutRecurringFeeAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Member>>(Members
            .Where(m => !m.IsSystemAccount && m.LeftOn == null && m.RecurringFeeTypeId == null)
            .ToList());

    public Task<bool> EmailExistsAsync(string email, int? exceptMemberId = null, CancellationToken ct = default) =>
        Task.FromResult(Members.Any(m => m.Id != exceptMemberId && m.Email == email));

    public Task<bool> MemberNumberExistsAsync(
        int memberNumber, int? exceptMemberId = null, CancellationToken ct = default) =>
        Task.FromResult(Members.Any(m => m.Id != exceptMemberId && m.MemberNumber == memberNumber));

    public Task<IReadOnlySet<int>> ListMemberNumbersAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<int>>(Members
            .Where(m => m.MemberNumber.HasValue)
            .Select(m => m.MemberNumber!.Value)
            .ToHashSet());

    public Task<IReadOnlySet<string>> ListEmailsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<string>>(Members
            .Where(m => m.Email != null)
            .Select(m => m.Email!)
            .ToHashSet(StringComparer.Ordinal));

    public Task<IReadOnlySet<string>> ListSystemAccountEmailsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<string>>(Members
            .Where(m => m.IsSystemAccount && m.Email != null)
            .Select(m => m.Email!)
            .ToHashSet(StringComparer.Ordinal));

    // Como EF tras guardar: la ficha nueva recibe su id al añadirse.
    public void Add(Member member)
    {
        if (member.Id == 0)
        {
            member.Id = _nextId++;
        }

        Members.Add(member);
    }

    public void AddHistoryEntry(MemberHistoryEntry entry) => History.Add(entry);

    public Task<bool> HasRolesAsync(int memberId, CancellationToken ct = default) =>
        Task.FromResult(Members.Any(m => m.Id == memberId && m.Roles.Count > 0));

    public Task<IReadOnlyList<MemberRole>> ListRolesAsync(int memberId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<MemberRole>>(
            Members.Where(m => m.Id == memberId).SelectMany(m => m.Roles).ToList());

    public void RemoveRoles(IEnumerable<MemberRole> roles)
    {
        foreach (var role in roles.ToList())
        {
            Members.Single(m => m.Id == role.MemberId).Roles.Remove(role);
        }
    }

    public Task RevokePendingMagicLinksAsync(int memberId, DateTime usedAtUtc, CancellationToken ct = default)
    {
        RevokedMagicLinks.Add((memberId, usedAtUtc, _unitOfWork?.InTransaction ?? false));
        return Task.CompletedTask;
    }

    public Task DeletePayerAliasesAsync(int memberId, CancellationToken ct = default)
    {
        DeletedPayerAliases.Add(memberId);
        PayerAliases.RemoveAll(a => a.MemberId == memberId);
        if (Members.FirstOrDefault(m => m.Id == memberId) is { } member)
        {
            member.PayerAliases.Clear();
        }

        return Task.CompletedTask;
    }

    public Task<bool> PayerAliasExistsAsync(int memberId, string text, CancellationToken ct = default) =>
        Task.FromResult(AllPayerAliases().Any(a => a.MemberId == memberId && a.Text == text && a.Id != 0));

    public Task<MemberPayerAlias?> FindPayerAliasAsync(int memberId, string text, CancellationToken ct = default) =>
        Task.FromResult(AllPayerAliases().FirstOrDefault(a => a.MemberId == memberId && a.Text == text));

    public void AddPayerAlias(MemberPayerAlias alias)
    {
        if (!PayerAliases.Contains(alias))
        {
            PayerAliases.Add(alias);
        }

        if (Members.FirstOrDefault(m => m.Id == alias.MemberId) is { } member
            && !member.PayerAliases.Contains(alias))
        {
            member.PayerAliases.Add(alias);
        }
    }

    public void RemovePayerAlias(MemberPayerAlias alias)
    {
        PayerAliases.Remove(alias);
        if (Members.FirstOrDefault(m => m.Id == alias.MemberId) is { } member)
        {
            member.PayerAliases.Remove(alias);
        }

        RemovedPayerAliases.Add(alias);
    }

    public Task<bool> HasMemberDataAsync(int memberId, CancellationToken ct = default) =>
        Task.FromResult(WithMemberData.Contains(memberId));

    public Task<bool> HasLinkedDataAsync(int memberId, CancellationToken ct = default) =>
        Task.FromResult(WithMemberData.Contains(memberId) || WithLinkedData.Contains(memberId));

    public Task RemoveWithOwnedRowsAsync(Member member, CancellationToken ct = default)
    {
        PayerAliases.RemoveAll(a => a.MemberId == member.Id);
        Members.Remove(member);
        Removed.Add(member);
        return Task.CompletedTask;
    }

    // Alias de la lista propia y de la navegación de cada ficha (la misma
    // instancia puede estar en los dos sitios), sin repetir.
    private List<MemberPayerAlias> AllPayerAliases() =>
        PayerAliases
            .Concat(Members.SelectMany(m => m.PayerAliases))
            .Distinct()
            .ToList();

    private void OnSaving()
    {
        var aliases = AllPayerAliases();

        // Índice único (MemberId, Text) de MemberPayerAliasConfiguration.
        if (aliases.GroupBy(a => (a.MemberId, a.Text)).Any(g => g.Count() > 1))
        {
            throw new UniqueConstraintException();
        }

        foreach (var alias in aliases.Where(a => a.Id == 0))
        {
            alias.Id = _nextPayerAliasId++;
        }
    }

    private static Member Copy(Member member)
    {
        var copy = new Member
        {
            Id = member.Id,
            MemberNumber = member.MemberNumber,
            IsSystemAccount = member.IsSystemAccount,
            FirstName = member.FirstName,
            LastName = member.LastName,
            Email = member.Email,
            Phone = member.Phone,
            NationalId = member.NationalId,
            PreferredCulture = member.PreferredCulture,
            Alias = member.Alias,
            CoHolderName = member.CoHolderName,
            Notes = member.Notes,
            JoinedOn = member.JoinedOn,
            LeftOn = member.LeftOn,
            RecurringFeeTypeId = member.RecurringFeeTypeId,
            RecurringFeeAmount = member.RecurringFeeAmount,
            LeaveReason = member.LeaveReason,
            AnonymizedAtUtc = member.AnonymizedAtUtc,
            SecurityStamp = member.SecurityStamp,
            InvitedAtUtc = member.InvitedAtUtc,
            LastLoginAtUtc = member.LastLoginAtUtc,
            CreatedAtUtc = member.CreatedAtUtc,
            UpdatedAtUtc = member.UpdatedAtUtc,
        };
        foreach (var role in member.Roles)
        {
            copy.Roles.Add(new MemberRole { MemberId = role.MemberId, Role = role.Role });
        }

        foreach (var alias in member.PayerAliases)
        {
            copy.PayerAliases.Add(new MemberPayerAlias { Id = alias.Id, MemberId = alias.MemberId, Text = alias.Text });
        }

        return copy;
    }
}

internal sealed class FakeAssociationClock(DateOnly today) : IAssociationClock
{
    public DateOnly Today { get; set; } = today;

    public int Calls { get; private set; }

    // Si se pidió alguna vez con una transacción abierta (no debe pasar).
    public bool CalledInsideTransaction { get; private set; }

    public FakeUnitOfWork? UnitOfWork { get; set; }

    public Task<DateOnly> TodayAsync(CancellationToken ct = default)
    {
        Calls++;
        CalledInsideTransaction |= UnitOfWork?.InTransaction ?? false;
        return Task.FromResult(Today);
    }

    // El día de hoy en UTC, como si la asociación estuviera en UTC.
    public Task<AssociationDayUtc> TodayRangeUtcAsync(CancellationToken ct = default)
    {
        Calls++;
        CalledInsideTransaction |= UnitOfWork?.InTransaction ?? false;
        var start = Today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        return Task.FromResult(new AssociationDayUtc(start, start.AddDays(1)));
    }
}

// IRoleAssignmentService mínimo: solo la regla del último administrador,
// con constancia de si se consultó dentro de la transacción.
internal sealed class FakeRoleAssignment(FakeUnitOfWork unitOfWork) : IRoleAssignmentService
{
    public HashSet<int> LastAdmins { get; } = [];

    public List<(int MemberId, bool InTransaction)> LastAdminChecks { get; } = [];

    public Task<bool> IsLastActiveAdminAsync(int memberId, CancellationToken ct = default)
    {
        LastAdminChecks.Add((memberId, unitOfWork.InTransaction));
        return Task.FromResult(LastAdmins.Contains(memberId));
    }

    public Task<RoleAssignmentResult> SetRolesAsync(
        int memberId, IReadOnlyCollection<AppRole> roles, int? byMemberId, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<RoleHolderRow>> ListRoleHoldersAsync(string? query, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<SystemAccountRow>> ListSystemAccountsAsync(
        int? viewerMemberId, CancellationToken ct = default) =>
        throw new NotSupportedException();
}

internal sealed class FakeEmailChangeNotifier : IMemberEmailChangeNotifier
{
    public List<(int MemberId, string OldEmail)> Notified { get; } = [];

    public Task NotifyAsync(Member member, string oldEmail, CancellationToken ct = default)
    {
        Notified.Add((member.Id, oldEmail));
        return Task.CompletedTask;
    }
}

internal sealed class FakePersonalDataEraser(FakeUnitOfWork unitOfWork) : IMemberPersonalDataEraser
{
    public List<(MemberErasure Erasure, bool InTransaction)> Erased { get; } = [];

    public Task EraseAsync(MemberErasure erasure, CancellationToken ct = default)
    {
        Erased.Add((erasure, unitOfWork.InTransaction));
        return Task.CompletedTask;
    }
}

internal sealed class FakeCapitalContributionRepository : ICapitalContributionRepository
{
    private int _nextId = 1;

    public List<CapitalContribution> Entries { get; } = [];

    public CapitalContribution AddEntry(int memberId, decimal amount)
    {
        var entry = new CapitalContribution
        {
            Id = _nextId++,
            MemberId = memberId,
            EntryDate = new DateOnly(2026, 3, 1),
            Amount = amount,
        };
        Entries.Add(entry);
        return entry;
    }

    public Task<CapitalContribution?> FindAsync(int memberId, int contributionId, CancellationToken ct = default) =>
        Task.FromResult(Entries.FirstOrDefault(e => e.Id == contributionId && e.MemberId == memberId));

    public Task<decimal> GetBalanceAsync(int memberId, CancellationToken ct = default) =>
        Task.FromResult(Entries.Where(e => e.MemberId == memberId).Sum(e => e.Amount));

    public void Add(CapitalContribution contribution)
    {
        contribution.Id = _nextId++;
        Entries.Add(contribution);
    }

    public void Remove(CapitalContribution contribution) => Entries.Remove(contribution);
}

internal sealed class FakeCapitalQueries : ICapitalContributionQueryService
{
    public Dictionary<int, string> Names { get; } = [];

    public int MemberCapitalCalls { get; private set; }

    public int OverviewCalls { get; private set; }

    public Task<MemberCapital?> GetMemberCapitalAsync(int memberId, CancellationToken ct = default)
    {
        MemberCapitalCalls++;
        return Task.FromResult<MemberCapital?>(new MemberCapital(memberId, 0m, []));
    }

    public Task<CapitalOverview> GetOverviewAsync(CancellationToken ct = default)
    {
        OverviewCalls++;
        return Task.FromResult(new CapitalOverview([], 0m));
    }

    public Task<IReadOnlyDictionary<int, string>> GetActorNamesAsync(
        IReadOnlyCollection<int> memberIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<int, string>>(Names
            .Where(pair => memberIds.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value));
}

internal sealed class FakeInvitationEmail : IMemberInvitationEmail
{
    public List<(int MemberId, string BaseUrl)> Sent { get; } = [];

    public Task EnqueueAsync(Member member, string baseUrl, CancellationToken ct = default)
    {
        Sent.Add((member.Id, baseUrl));
        return Task.CompletedTask;
    }
}

internal sealed class FakeInvitationLink(string? baseUrl) : IMemberInvitationLink
{
    public string? BaseUrl { get; set; } = baseUrl;

    public string? GetBaseUrl() => BaseUrl;
}

internal sealed class FakeInvitationService : IMemberInvitationService
{
    public List<int> Invited { get; } = [];

    public Task<bool> InviteAsync(int memberId, CancellationToken ct = default)
    {
        Invited.Add(memberId);
        return Task.FromResult(true);
    }

    public Task<int> InviteNeverLoggedInAsync(CancellationToken ct = default) =>
        throw new NotSupportedException();
}

internal sealed class FakeRecurringFeeService : IRecurringFeeService
{
    public List<DateOnly> EnsureCalls { get; } = [];

    public Task<int> EnsureChargesAsync(DateOnly today, CancellationToken ct = default)
    {
        EnsureCalls.Add(today);
        return Task.FromResult(0);
    }

    public Task<FeeCharge> EnsureMonthChargeAsync(int memberId, DateOnly periodStart, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<SuggestedMonth> SuggestMonthAsync(
        int memberId, DateOnly bookingDate, decimal? amount = null, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<MonthOption>> GetMonthOptionsAsync(
        int memberId, DateOnly bookingDate, decimal? amount = null, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<int>> OrderChargesForAmountAsync(
        int memberId, DateOnly chosenMonth, decimal amount, CancellationToken ct = default) =>
        throw new NotSupportedException();
}
