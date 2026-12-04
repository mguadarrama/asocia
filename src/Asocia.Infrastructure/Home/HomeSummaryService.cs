using Asocia.Core.Banking;
using Asocia.Core.Email;
using Asocia.Core.Fees;
using Asocia.Core.Home;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Home;

// Resumen de Inicio por rol. Reutiliza los servicios que ya calculan cada
// cifra (cuotas, caja y banco, directorio, privacidad y cola de emails) y
// solo consulta la base de datos para los contadores que no tienen servicio
// propio. Los bloques que la sesión no puede ver no se calculan.
public sealed class HomeSummaryService(
    AsociaDbContext db,
    IFeeChargeQueryService fees,
    IAccountStatementReport statement,
    IMemberDirectoryService members,
    IBankStatementImporter imports,
    IOutboxService outbox,
    IPrivacySettingsService privacy,
    IAssociationSettingsProvider settings,
    TimeProvider time) : IHomeSummaryService
{
    // Mismo valor que MemberInvitationService.Category (capa Web). La cola no
    // tiene una constante en Core y no se toca desde aquí.
    private const string InvitationCategory = "invitation";

    private const int RecentDays = 30;

    public async Task<HomeSummary> GetAsync(
        HomeSummaryRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var roles = request.Roles;
        var isTreasury = HasAny(roles, AppRole.Treasurer, AppRole.Admin);
        var isSecretary = HasAny(roles, AppRole.Secretary, AppRole.Admin);
        var readsTreasury = HasAny(
            roles, AppRole.Secretary, AppRole.President, AppRole.Admin);
        var isAdmin = HasAny(roles, AppRole.Admin);

        var today = await TodayAsync(ct);

        var member = await BuildMemberAsync(request.MemberId, ct);
        var treasury = isTreasury ? await BuildTreasuryAsync(ct) : null;
        var secretary = isSecretary ? await BuildSecretaryAsync(today, ct) : null;
        var accounts = readsTreasury ? await BuildAccountsAsync(today, ct) : null;
        var admin = isAdmin ? await BuildAdminAsync(ct) : null;

        return new HomeSummary(member, treasury, secretary, accounts, admin);
    }

    private async Task<HomeMemberBlock?> BuildMemberAsync(int memberId, CancellationToken ct)
    {
        var isSystemAccount = await db.Members
            .AsNoTracking()
            .Where(m => m.Id == memberId)
            .Select(m => m.IsSystemAccount)
            .FirstOrDefaultAsync(ct);

        if (isSystemAccount)
        {
            return null;
        }

        var charges = await fees.GetByMemberAsync(memberId, ct);
        var pending = charges.Rows.Count(
            row => row.Status != FeeChargeStatus.Cancelled && row.Pending > 0);

        return new HomeMemberBlock(pending, charges.TotalPending);
    }

    private async Task<HomeTreasuryBlock> BuildTreasuryAsync(CancellationToken ct)
    {
        // Ingresos pendientes de emparejar. La pantalla «Revisar ingresos» los
        // cuenta por cuenta; Inicio suma todas.
        var incomesToReview = await db.BankTransactions
            .AsNoTracking()
            .CountAsync(t => t.Amount > 0 && t.Status == BankTransactionStatus.Unreviewed, ct);

        // Misma definición de la cola que LedgerMovementQueryService.PendingQuery:
        // gastos sin revisar e ingresos marcados como «No es cuota».
        var unclassified = await db.BankTransactions
            .AsNoTracking()
            .CountAsync(
                t => (t.Amount < 0 && t.Status == BankTransactionStatus.Unreviewed)
                    || (t.Amount > 0 && t.Status == BankTransactionStatus.NotAFee),
                ct);

        var overdue = await fees.ListAsync(
            new FeeChargeListQuery(Status: "overdue"), ct);

        var history = await imports.ListImportsAsync(ct);
        var lastImportAtUtc = history.Count > 0 ? history[0].ImportedAtUtc : (DateTime?)null;

        return new HomeTreasuryBlock(
            incomesToReview,
            unclassified,
            overdue.Totals.Count,
            overdue.Totals.Pending,
            lastImportAtUtc);
    }

    private async Task<HomeSecretaryBlock> BuildSecretaryAsync(
        DateOnly today, CancellationToken ct)
    {
        var since = today.AddDays(-RecentDays);

        var joined = await db.Members
            .AsNoTracking()
            .OnlyRealMembers()
            .CountAsync(m => m.JoinedOn >= since && m.JoinedOn <= today, ct);

        var left = await db.Members
            .AsNoTracking()
            .OnlyRealMembers()
            .CountAsync(m => m.LeftOn != null && m.LeftOn >= since && m.LeftOn <= today, ct);

        var withoutEmail = (await members.ListAsync(
            new MemberListQuery(null, "noemail", PageSize: 1), ct)).TotalCount;

        var failedInvitations = await db.OutboxMessages
            .AsNoTracking()
            .CountAsync(
                m => m.Category == InvitationCategory && m.Status == OutboxStatus.Failed,
                ct);

        var pendingAnonymizations = await privacy.GetCandidateCountAsync(ct) ?? 0;

        return new HomeSecretaryBlock(
            joined, left, withoutEmail, failedInvitations, pendingAnonymizations);
    }

    private async Task<HomeAccountsBlock> BuildAccountsAsync(
        DateOnly today, CancellationToken ct)
    {
        // El informe de un día da el saldo al cierre de hoy con la misma
        // cadena de saldos que «Estado de cuentas».
        var report = await statement.BuildAsync(today, today, ct);

        // Pendiente de cobro: todas las cuotas no anuladas que aún deben algo.
        var allCharges = await fees.ListAsync(new FeeChargeListQuery(Status: "all"), ct);

        return new HomeAccountsBlock(
            report.ClosingBank,
            report.ClosingCash,
            allCharges.Totals.Pending);
    }

    private async Task<HomeAdminBlock> BuildAdminAsync(CancellationToken ct)
    {
        var stats = await outbox.GetStatsAsync(ct);
        return new HomeAdminBlock(stats.Failed, stats.Pending);
    }

    // «Hoy» en la zona horaria de la asociación, igual que las cuotas y la
    // cola de emails.
    private async Task<DateOnly> TodayAsync(CancellationToken ct)
    {
        var configuration = await settings.GetAsync(ct);
        var zone = AssociationTimeZone.Resolve(configuration.TimeZoneId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(time.GetUtcNow().UtcDateTime, zone);
        return DateOnly.FromDateTime(local);
    }

    private static bool HasAny(IReadOnlyCollection<AppRole> roles, params AppRole[] wanted) =>
        roles.Any(role => wanted.Contains(role));
}
