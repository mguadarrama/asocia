using Asocia.Core.Common;
using Asocia.Core.Members;
using Asocia.Core.Settings;

namespace Asocia.Tests.Settings.UseCases;

// Adaptadores falsos en memoria para probar los casos de uso de Settings
// sin SQLite ni disco.
internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int SaveCount { get; private set; }

    // Transacciones reales abiertas (las «de paso» no cuentan).
    public int TransactionsBegun { get; private set; }

    public int TransactionsCommitted { get; private set; }

    // Transacciones pedidas con otra ya abierta: como EfUnitOfWork, son
    // «de paso» y no confirman ni deshacen nada.
    public int NestedTransactionsBegun { get; private set; }

    public bool InTransaction { get; private set; }

    public bool HasActiveTransaction => InTransaction;

    // Cuántos SaveChanges se hicieron dentro de una transacción abierta.
    public int SavesInsideTransaction { get; private set; }

    public Exception? FailOnSave { get; set; }

    // Se ejecuta en cada guardado, antes de contarlo: los repositorios
    // falsos lo usan para dar id a las filas nuevas, como EF.
    public event Action? Saving;

    public Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        if (FailOnSave is { } failure)
        {
            throw failure;
        }

        Saving?.Invoke();
        SaveCount++;
        if (InTransaction)
        {
            SavesInsideTransaction++;
        }

        return Task.FromResult(1);
    }

    public Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct = default)
    {
        if (InTransaction)
        {
            NestedTransactionsBegun++;
            return Task.FromResult<IUnitOfWorkTransaction>(PassThrough.Instance);
        }

        TransactionsBegun++;
        InTransaction = true;
        return Task.FromResult<IUnitOfWorkTransaction>(new Transaction(this));
    }

    private sealed class Transaction(FakeUnitOfWork owner) : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken ct = default)
        {
            owner.TransactionsCommitted++;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            owner.InTransaction = false;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class PassThrough : IUnitOfWorkTransaction
    {
        public static readonly PassThrough Instance = new();

        public Task CommitAsync(CancellationToken ct = default) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

internal sealed class FakeAssociationSettingsRepository : IAssociationSettingsRepository
{
    public AssociationSettings? Row { get; set; }

    public bool Added { get; private set; }

    public Task<AssociationSettings?> FindAsync(CancellationToken ct = default) =>
        Task.FromResult(Row);

    public void Add(AssociationSettings settings)
    {
        Row = settings;
        Added = true;
    }
}

internal sealed class FakeLogoStorage : IAssociationLogoStorage
{
    public Dictionary<string, byte[]> Files { get; } = [];

    public List<string?> Deleted { get; } = [];

    public Task SaveAsync(string fileName, byte[] content, CancellationToken ct = default)
    {
        Files[fileName] = content;
        return Task.CompletedTask;
    }

    public void DeleteQuietly(string? fileName)
    {
        Deleted.Add(fileName);
        if (fileName is not null)
        {
            Files.Remove(fileName);
        }
    }
}

internal sealed class FakeSettingsProvider(AssociationSettings settings) : IAssociationSettingsProvider
{
    public AssociationSettings Settings { get; set; } = settings;

    public int Invalidations { get; private set; }

    public Task<AssociationSettings> GetAsync(CancellationToken ct = default) =>
        Task.FromResult(Settings);

    public void Invalidate() => Invalidations++;
}

// Las fichas pueden ser las de un FakeMemberRepository (Members): así los
// dos puertos ven los mismos socios, como en un scope real.
internal sealed class FakeMemberRoleRepository(List<Member>? members = null) : IMemberRoleRepository
{
    public List<Member> Members { get; } = members ?? [];

    public Member AddMember(int id, bool active = true, bool systemAccount = false, params AppRole[] roles)
    {
        var member = new Member
        {
            Id = id,
            FirstName = "Persona",
            LastName = $"Inventada {id}",
            IsSystemAccount = systemAccount,
            SecurityStamp = "sello-inicial",
            LeftOn = active ? null : new DateOnly(2026, 1, 1),
        };
        foreach (var role in roles)
        {
            member.Roles.Add(new MemberRole { MemberId = id, Role = role, Member = member });
        }

        Members.Add(member);
        return member;
    }

    public Task<bool> IsAdminAsync(int memberId, CancellationToken ct = default) =>
        Task.FromResult(Members.Any(
            m => m.Id == memberId && m.Roles.Any(r => r.Role == AppRole.Admin)));

    public Task<bool> AnyOtherActiveAdminAsync(int memberId, CancellationToken ct = default) =>
        Task.FromResult(Members.Any(
            m => m.Id != memberId
                && m.LeftOn == null
                && m.Roles.Any(r => r.Role == AppRole.Admin)));

    public void Add(MemberRole role) =>
        Members.Single(m => m.Id == role.MemberId).Roles.Add(role);

    public void Remove(MemberRole role) =>
        Members.Single(m => m.Id == role.MemberId).Roles.Remove(role);
}

internal sealed class FakeRoleQueries : IRoleAssignmentQueryService
{
    public IReadOnlyList<RoleHolderRow> Holders { get; set; } = [];

    public IReadOnlyList<SystemAccountRow> Accounts { get; set; } = [];

    public string? LastQuery { get; private set; }

    public int? LastViewer { get; private set; }

    public Task<IReadOnlyList<RoleHolderRow>> ListRoleHoldersAsync(
        string? query, CancellationToken ct = default)
    {
        LastQuery = query;
        return Task.FromResult(Holders);
    }

    public Task<IReadOnlyList<SystemAccountRow>> ListSystemAccountsAsync(
        int? viewerMemberId, CancellationToken ct = default)
    {
        LastViewer = viewerMemberId;
        return Task.FromResult(Accounts);
    }
}

internal sealed class FakePrivacyQueries : IPrivacySettingsQueryService
{
    public List<PrivacyCandidate> Candidates { get; } = [];

    public Dictionary<int, int?> MemberNumbers { get; } = [];

    public int? CandidateCount { get; set; }

    public Task<PrivacySettingsPage> GetAsync(CancellationToken ct = default) =>
        Task.FromResult(new PrivacySettingsPage(5, "Aviso inventat", Candidates));

    public Task<int?> GetCandidateCountAsync(CancellationToken ct = default) =>
        Task.FromResult(CandidateCount);

    public Task<IReadOnlyList<PrivacyCandidate>> ListCandidatesAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PrivacyCandidate>>(Candidates);

    public Task<PrivacyAnonymizationTarget?> FindAnonymizationTargetAsync(
        int memberId, CancellationToken ct = default) =>
        Task.FromResult(MemberNumbers.TryGetValue(memberId, out var number)
            ? new PrivacyAnonymizationTarget(memberId, number)
            : null);
}

internal sealed class FakeAnonymizer : IMemberAnonymizer
{
    public List<(int MemberId, int AdminId, bool AtMemberRequest)> Single { get; } = [];

    public List<(IReadOnlyCollection<int> MemberIds, int AdminId)> Many { get; } = [];

    public Task AnonymizeAsync(
        int memberId, int adminMemberId, bool atMemberRequest = false, CancellationToken ct = default)
    {
        Single.Add((memberId, adminMemberId, atMemberRequest));
        return Task.CompletedTask;
    }

    public Task AnonymizeAsync(MemberAnonymizationCommand command, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<int> AnonymizeManyAsync(
        IReadOnlyCollection<int> memberIds, int adminMemberId, CancellationToken ct = default)
    {
        Many.Add((memberIds, adminMemberId));
        return Task.FromResult(memberIds.Count);
    }
}
