using Asocia.Core.Fees;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Fees;

// Lecturas de las páginas de cuotas. Devuelve records de lectura (nunca
// entidades con seguimiento) y concentra los filtros, el orden y los totales
// para que la API use exactamente lo mismo que la página Razor.
public sealed class FeeChargeQueryService(
    AsociaDbContext db,
    TimeProvider time,
    IAssociationSettingsProvider settings,
    IFeePeriodCalculator periods) : IFeeChargeQueryService
{
    public async Task<FeeChargeListPage> ListAsync(
        FeeChargeListQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var status = FeeChargeListStatuses.Parse(query.Status);
        var today = await FeeClock.TodayAsync(time, settings, ct);
        var rows = await LoadRowsAsync(query, status, today, ct);

        var feeTypes = await db.FeeTypes
            .AsNoTracking()
            .OrderBy(t => t.Name)
            .Select(t => new FeeTypeOption(
                t.Id, t.Name, t.Kind, t.Period, t.DefaultAmount))
            .ToListAsync(ct);

        var open = rows.Where(r => r.Status != FeeChargeStatus.Cancelled).ToList();
        return new FeeChargeListPage(
            status,
            feeTypes,
            rows,
            new FeeChargeTotals(
                open.Count,
                open.Sum(r => r.Amount),
                open.Sum(r => r.Paid),
                open.Sum(r => r.Pending)));
    }

    public async Task<IReadOnlyList<FeeChargeItem>> ExportAsync(
        FeeChargeListQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var status = FeeChargeListStatuses.Parse(query.Status);
        var today = await FeeClock.TodayAsync(time, settings, ct);
        return await LoadRowsAsync(query, status, today, ct);
    }

    public async Task<FeeChargeItem?> GetChargeAsync(
        int chargeId, CancellationToken ct = default)
    {
        var today = await FeeClock.TodayAsync(time, settings, ct);
        var charge = await db.FeeCharges
            .AsNoTracking()
            .Include(c => c.Member)
            .Include(c => c.FeeType)
            .Include(c => c.Payments)
            .FirstOrDefaultAsync(c => c.Id == chargeId, ct);

        if (charge is null)
        {
            return null;
        }

        var item = ToItem(charge, today);
        var receipts = await ReceiptsByChargeAsync([item], ct);
        return receipts.TryGetValue(item.Id, out var receipt) ? item with { Receipt = receipt } : item;
    }

    public async Task<FeeChargeCreateForm> GetCreateFormAsync(CancellationToken ct = default)
    {
        var members = await db.Members
            .AsNoTracking()
            .OnlyRealMembers()
            .Where(m => m.LeftOn == null)
            .OrderBy(m => m.MemberNumber)
            .Select(m => new FeeMemberOption(
                m.Id, m.MemberNumber, m.FirstName + " " + m.LastName))
            .ToListAsync(ct);

        var feeTypes = await db.FeeTypes
            .AsNoTracking()
            .Where(t => t.Kind != FeeKind.Periodic && t.IsActive)
            .OrderBy(t => t.Name)
            .Select(t => new FeeTypeOption(
                t.Id, t.Name, t.Kind, t.Period, t.DefaultAmount))
            .ToListAsync(ct);

        return new FeeChargeCreateForm(members, feeTypes);
    }

    public async Task<FeeChargeGenerateForm> GetGenerateFormAsync(
        int? feeTypeId, int? year, string? periodStart, CancellationToken ct = default)
    {
        var currentYear = (await FeeClock.TodayAsync(time, settings, ct)).Year;
        var selectedYear = year ?? currentYear;

        var feeTypes = await db.FeeTypes
            .AsNoTracking()
            .Where(t => t.Kind == FeeKind.Periodic && t.IsActive)
            .OrderBy(t => t.Name)
            .Select(t => new FeeTypeOption(
                t.Id, t.Name, t.Kind, t.Period, t.DefaultAmount))
            .ToListAsync(ct);

        var selectedType = feeTypeId.HasValue
            ? feeTypes.FirstOrDefault(t => t.Id == feeTypeId.Value)
            : null;
        if (selectedType is null)
        {
            return new FeeChargeGenerateForm(
                feeTypes, null, [], null, selectedYear, currentYear, false, 0, 0);
        }

        var ranges = periods.GetPeriods(selectedType.Period, selectedYear);
        var selectedRange = ranges.FirstOrDefault(r =>
            r.Start.ToString("yyyy-MM-dd") == (periodStart?.Trim() ?? ""));
        if (selectedRange is null)
        {
            return new FeeChargeGenerateForm(
                feeTypes, selectedType, ranges, null, selectedYear, currentYear, false, 0, 0);
        }

        var start = selectedRange.Start;
        var activeCount = await db.Members
            .OnlyRealMembers()
            .CountAsync(m => m.JoinedOn <= start && (m.LeftOn == null || m.LeftOn > start), ct);
        var existingCount = await db.FeeCharges
            .CountAsync(c => c.FeeTypeId == selectedType.Id && c.PeriodStart == start, ct);

        var toCreate = Math.Max(0, activeCount - existingCount);
        return new FeeChargeGenerateForm(
            feeTypes,
            selectedType,
            ranges,
            selectedRange,
            selectedYear,
            currentYear,
            true,
            toCreate,
            activeCount - toCreate);
    }

    public async Task<MemberCharges> GetByMemberAsync(
        int memberId, CancellationToken ct = default)
    {
        var today = await FeeClock.TodayAsync(time, settings, ct);
        var charges = await db.FeeCharges
            .AsNoTracking()
            .Include(c => c.FeeType)
            .Include(c => c.Payments)
            .Where(c => c.MemberId == memberId)
            .OrderBy(c => c.DueDate)
            .ThenBy(c => c.Id)
            .ToListAsync(ct);

        var rows = await AttachReceiptsAsync(
            charges.Select(c => ToItem(c, today)).ToList(), ct);
        return new MemberCharges(
            rows,
            rows.Where(r => r.Status != FeeChargeStatus.Cancelled).Sum(r => r.Pending));
    }

    public async Task<int?> GetPaymentBankTransactionIdAsync(
        int paymentId, CancellationToken ct = default) =>
        await db.FeePayments
            .AsNoTracking()
            .Where(p => p.Id == paymentId)
            .Select(p => p.BankTransactionId)
            .FirstOrDefaultAsync(ct);

    private async Task<List<FeeChargeItem>> LoadRowsAsync(
        FeeChargeListQuery query,
        FeeChargeListStatus status,
        DateOnly today,
        CancellationToken ct)
    {
        var charges = await Filtered(query)
            .OrderBy(c => c.DueDate)
            .ThenBy(c => c.Member!.MemberNumber)
            .ToListAsync(ct);

        var rows = charges
            .Select(c => ToItem(c, today))
            .Where(r => MatchesStatus(r, status, today))
            .ToList();
        return await AttachReceiptsAsync(rows, ct);
    }

    // Una sola consulta más, sea cual sea el número de filas: el recibo
    // emitido de cada cuota o, si no lo hay, el último anulado.
    private async Task<List<FeeChargeItem>> AttachReceiptsAsync(
        List<FeeChargeItem> rows, CancellationToken ct)
    {
        var byCharge = await ReceiptsByChargeAsync(rows, ct);
        return rows
            .Select(r => byCharge.TryGetValue(r.Id, out var receipt) ? r with { Receipt = receipt } : r)
            .ToList();
    }

    private async Task<Dictionary<int, ReceiptInfo>> ReceiptsByChargeAsync(
        IReadOnlyList<FeeChargeItem> rows, CancellationToken ct)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var chargeIds = rows.Select(r => r.Id).ToList();
        var receipts = await db.Receipts
            .AsNoTracking()
            .Where(r => chargeIds.Contains(r.FeeChargeId))
            .ToListAsync(ct);

        return receipts
            .GroupBy(r => r.FeeChargeId)
            .ToDictionary(g => g.Key, g => ReceiptQueryService.ToInfo(ReceiptQueryService.PickCurrent(g)!));
    }

    private IQueryable<FeeCharge> Filtered(FeeChargeListQuery query)
    {
        var charges = db.FeeCharges
            .AsNoTracking()
            .Include(c => c.Member)
            .Include(c => c.FeeType)
            .Include(c => c.Payments)
            // Una cuenta técnica no es socio: nunca aparece en «Quién debe qué».
            .Where(c => !c.Member!.IsSystemAccount);

        if (query.FeeTypeId.HasValue)
        {
            charges = charges.Where(c => c.FeeTypeId == query.FeeTypeId.Value);
        }

        if (query.Year.HasValue)
        {
            charges = charges.Where(
                c => c.PeriodStart.HasValue && c.PeriodStart.Value.Year == query.Year.Value);
        }

        var term = query.Member?.Trim() ?? "";
        if (term.Length > 0)
        {
            var lower = term.ToLowerInvariant();
            charges = int.TryParse(term, out var number)
                ? charges.Where(c =>
                    c.Member!.MemberNumber == number
                    || c.Member!.FirstName.Contains(term)
                    || c.Member!.LastName.Contains(term)
                    || (c.Member!.Email != null && c.Member!.Email.Contains(lower)))
                : charges.Where(c =>
                    c.Member!.FirstName.Contains(term)
                    || c.Member!.LastName.Contains(term)
                    || (c.Member!.Email != null && c.Member!.Email.Contains(lower)));
        }

        return charges;
    }

    // El mes siguiente, generado por adelantado, no cuenta como pendiente
    // hasta que vence (DueDate posterior a hoy).
    private static bool MatchesStatus(FeeChargeItem row, FeeChargeListStatus status, DateOnly today)
    {
        var due = row.DueDate <= today;
        var passesDue = row.Status switch
        {
            FeeChargeStatus.Pending => due,
            FeeChargeStatus.PartiallyPaid => due,
            _ => true,
        };

        return passesDue && status switch
        {
            FeeChargeListStatus.Pending => row.Status == FeeChargeStatus.Pending,
            FeeChargeListStatus.Partial => row.Status == FeeChargeStatus.PartiallyPaid,
            FeeChargeListStatus.Paid => row.Status == FeeChargeStatus.Paid,
            FeeChargeListStatus.Overdue => row.Overdue,
            FeeChargeListStatus.Cancelled => row.Status == FeeChargeStatus.Cancelled,
            FeeChargeListStatus.All => true,
            _ => row.Status is FeeChargeStatus.Pending or FeeChargeStatus.PartiallyPaid,
        };
    }

    private static FeeChargeItem ToItem(FeeCharge charge, DateOnly today)
    {
        var paid = charge.Payments.Sum(p => p.Amount);
        var state = FeeChargeStatusCalculator.Compute(charge, charge.Payments, today);
        return new FeeChargeItem
        {
            Id = charge.Id,
            MemberId = charge.MemberId,
            MemberNumber = charge.Member?.MemberNumber,
            MemberName = charge.Member?.FullName ?? "",
            FeeTypeName = charge.FeeType?.Name ?? "",
            Concept = charge.Concept,
            PeriodStart = charge.PeriodStart,
            PeriodEnd = charge.PeriodEnd,
            Amount = charge.Amount,
            DueDate = charge.DueDate,
            CancelledAtUtc = charge.CancelledAtUtc,
            CancelReason = charge.CancelReason,
            Paid = paid,
            Pending = state.PendingAmount,
            Status = state.Status,
            Overdue = state.IsOverdue,
            Payments = charge.Payments
                .OrderBy(p => p.PaidOn)
                .ThenBy(p => p.Id)
                .Select(ToPaymentItem)
                .ToList(),
        };
    }

    private static FeePaymentItem ToPaymentItem(FeePayment payment) =>
        new(
            payment.Id,
            payment.Amount,
            payment.PaidOn,
            payment.Method,
            payment.BankTransactionId,
            payment.Notes);
}
