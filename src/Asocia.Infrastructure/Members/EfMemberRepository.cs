using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Members;

// IMemberRepository sobre el AsociaDbContext del scope. Las consultas que
// miran tablas de otros módulos (HasMemberDataAsync, HasLinkedDataAsync y
// los enlaces mágicos) son de la ficha: deciden qué se puede hacer con ella.
public sealed class EfMemberRepository(AsociaDbContext db) : IMemberRepository
{
    public Task<Member?> FindAsync(int memberId, CancellationToken ct = default) =>
        db.Members.FirstOrDefaultAsync(m => m.Id == memberId, ct);

    public Task<Member?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
        db.Members.FirstOrDefaultAsync(m => m.Email == normalizedEmail, ct);

    public Task<Member?> FindUntrackedAsync(int memberId, CancellationToken ct = default) =>
        db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == memberId, ct);

    public Task<Member?> FindWithRolesAsync(int memberId, CancellationToken ct = default) =>
        db.Members
            .Include(m => m.Roles)
            .FirstOrDefaultAsync(m => m.Id == memberId, ct);

    public Task<Member?> FindWithRolesUntrackedAsync(int memberId, CancellationToken ct = default) =>
        db.Members
            .AsNoTracking()
            .Include(m => m.Roles)
            .FirstOrDefaultAsync(m => m.Id == memberId, ct);

    public Task<Member?> FindActiveMemberWithRolesAsync(int memberId, CancellationToken ct = default) =>
        db.Members
            .Include(m => m.Roles)
            .SingleOrDefaultAsync(m => m.Id == memberId && m.LeftOn == null, ct);

    public Task<Member?> FindRealMemberAsync(int memberId, CancellationToken ct = default) =>
        db.Members.OnlyRealMembers().FirstOrDefaultAsync(m => m.Id == memberId, ct);

    public Task<bool> IsRealMemberAsync(int memberId, CancellationToken ct = default) =>
        db.Members.AsNoTracking().OnlyRealMembers().AnyAsync(m => m.Id == memberId, ct);

    public async Task<IReadOnlyList<Member>> ListActiveNeverLoggedInWithEmailAsync(
        CancellationToken ct = default) =>
        await db.Members
            .OnlyRealMembers()
            .Where(m => m.LeftOn == null && m.LastLoginAtUtc == null && m.Email != null)
            .OrderBy(m => m.MemberNumber)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<int>> ListRealMemberIdsActiveOnAsync(
        DateOnly date, CancellationToken ct = default) =>
        await db.Members
            .OnlyRealMembers()
            .Where(m => m.JoinedOn <= date && (m.LeftOn == null || m.LeftOn > date))
            .Select(m => m.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Member>> ListRealMembersWithRecurringFeeAsync(
        CancellationToken ct = default) =>
        await db.Members
            .OnlyRealMembers()
            .Where(m => m.RecurringFeeTypeId != null)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Member>> ListActiveRealMembersWithoutRecurringFeeAsync(
        CancellationToken ct = default) =>
        await db.Members
            .OnlyRealMembers()
            .Where(m => m.LeftOn == null && m.RecurringFeeTypeId == null)
            .ToListAsync(ct);

    public Task<bool> EmailExistsAsync(
        string email, int? exceptMemberId = null, CancellationToken ct = default) =>
        exceptMemberId is { } except
            ? db.Members.AnyAsync(m => m.Id != except && m.Email == email, ct)
            : db.Members.AnyAsync(m => m.Email == email, ct);

    public Task<bool> MemberNumberExistsAsync(
        int memberNumber, int? exceptMemberId = null, CancellationToken ct = default) =>
        exceptMemberId is { } except
            ? db.Members.AnyAsync(m => m.Id != except && m.MemberNumber == memberNumber, ct)
            : db.Members.AnyAsync(m => m.MemberNumber == memberNumber, ct);

    public async Task<IReadOnlySet<int>> ListMemberNumbersAsync(CancellationToken ct = default) =>
        (await db.Members
            .Where(m => m.MemberNumber != null)
            .Select(m => m.MemberNumber!.Value)
            .ToListAsync(ct)).ToHashSet();

    public async Task<IReadOnlySet<string>> ListEmailsAsync(CancellationToken ct = default) =>
        (await db.Members
            .Where(m => m.Email != null)
            .Select(m => m.Email!)
            .ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);

    public async Task<IReadOnlySet<string>> ListSystemAccountEmailsAsync(CancellationToken ct = default) =>
        (await db.Members
            .OnlySystemAccounts()
            .Where(m => m.Email != null)
            .Select(m => m.Email!)
            .ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);

    public void Add(Member member) => db.Members.Add(member);

    public void AddHistoryEntry(MemberHistoryEntry entry) => db.MemberHistoryEntries.Add(entry);

    public Task<bool> HasRolesAsync(int memberId, CancellationToken ct = default) =>
        db.MemberRoles.AnyAsync(r => r.MemberId == memberId, ct);

    public async Task<IReadOnlyList<MemberRole>> ListRolesAsync(int memberId, CancellationToken ct = default) =>
        await db.MemberRoles
            .Where(r => r.MemberId == memberId)
            .ToListAsync(ct);

    public void RemoveRoles(IEnumerable<MemberRole> roles) => db.MemberRoles.RemoveRange(roles);

    public Task RevokePendingMagicLinksAsync(int memberId, DateTime usedAtUtc, CancellationToken ct = default) =>
        db.MagicLinkTokens
            .Where(t => t.MemberId == memberId && t.UsedAtUtc == null)
            .ExecuteUpdateAsync(t => t.SetProperty(x => x.UsedAtUtc, usedAtUtc), ct);

    public Task DeletePayerAliasesAsync(int memberId, CancellationToken ct = default) =>
        db.MemberPayerAliases.Where(a => a.MemberId == memberId).ExecuteDeleteAsync(ct);

    public Task<bool> PayerAliasExistsAsync(int memberId, string text, CancellationToken ct = default) =>
        db.MemberPayerAliases.AnyAsync(a => a.MemberId == memberId && a.Text == text, ct);

    public Task<MemberPayerAlias?> FindPayerAliasAsync(int memberId, string text, CancellationToken ct = default) =>
        db.MemberPayerAliases.FirstOrDefaultAsync(a => a.MemberId == memberId && a.Text == text, ct);

    public void AddPayerAlias(MemberPayerAlias alias) => db.MemberPayerAliases.Add(alias);

    public void RemovePayerAlias(MemberPayerAlias alias) => db.MemberPayerAliases.Remove(alias);

    public async Task<bool> HasMemberDataAsync(int memberId, CancellationToken ct = default) =>
        await db.FeeCharges.AnyAsync(c => c.MemberId == memberId, ct)
        || await db.FeePayments.AnyAsync(
            p => p.RecordedByMemberId == memberId || p.FeeCharge!.MemberId == memberId, ct)
        || await db.CashEntries.AnyAsync(e => e.CreatedByMemberId == memberId, ct)
        // El capital social tambien es dinero de la ficha: un socio con
        // aportaciones no se convierte en cuenta tecnica.
        || await db.CapitalContributions.AnyAsync(c => c.MemberId == memberId, ct);

    public async Task<bool> HasLinkedDataAsync(int memberId, CancellationToken ct = default) =>
        await HasMemberDataAsync(memberId, ct)
        || await db.BankStatementImports.AnyAsync(i => i.ImportedByMemberId == memberId, ct)
        || await db.BankTransactions.AnyAsync(t => t.ReviewedByMemberId == memberId, ct)
        || await db.CategoryRules.AnyAsync(r => r.CreatedByMemberId == memberId, ct)
        // Quien apunto movimientos de capital de otros socios no se borra:
        // la clave foranea es Restrict.
        || await db.CapitalContributions.AnyAsync(c => c.RecordedByMemberId == memberId, ct)
        || await db.MemberHistoryEntries.AnyAsync(h => h.ByMemberId == memberId, ct);

    public async Task RemoveWithOwnedRowsAsync(Member member, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(member);

        var memberId = member.Id;
        await db.MemberPayerAliases.Where(a => a.MemberId == memberId).ExecuteDeleteAsync(ct);
        await db.MemberRoles.Where(r => r.MemberId == memberId).ExecuteDeleteAsync(ct);
        await db.MagicLinkTokens.Where(t => t.MemberId == memberId).ExecuteDeleteAsync(ct);
        await db.MemberHistoryEntries.Where(h => h.MemberId == memberId).ExecuteDeleteAsync(ct);
        db.Members.Remove(member);
    }
}
