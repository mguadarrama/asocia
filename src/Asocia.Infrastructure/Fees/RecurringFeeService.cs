using Asocia.Core.Fees;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Fees;

// Generación automática de meses de cuota mensual. Cada cargo mensual es
// un FeeCharge normal con PeriodStart = día 1, PeriodEnd = último día,
// DueDate = día DueDay y Concept neutro «yyyy-MM» (el texto «Cuota marzo
// 2026» se forma en la vista con el idioma vigente, para no congelar un
// idioma en la base de datos). La idempotencia la garantiza el índice
// único (MemberId, FeeTypeId, PeriodStart): antes de insertar se comprueba
// qué meses ya existen, y si dos llamadas corren a la vez la que pierde
// ignora la violación de unicidad.
public sealed class RecurringFeeService(AsociaDbContext db, TimeProvider time) : IRecurringFeeService
{
    public async Task<int> EnsureChargesAsync(DateOnly today, CancellationToken ct = default)
    {
        var members = await db.Members
            .Where(m => m.RecurringFeeTypeId != null)
            .Include(m => m.RecurringFeeType)
            .ToListAsync(ct);

        var created = 0;
        foreach (var member in members)
        {
            created += await EnsureMemberAsync(member, today, ct);
        }

        return created;
    }

    public async Task<FeeCharge> EnsureMonthChargeAsync(int memberId, DateOnly periodStart, CancellationToken ct = default)
    {
        var first = new DateOnly(periodStart.Year, periodStart.Month, 1);
        var (member, feeType) = await LoadRecurringAsync(memberId, ct);
        var existing = await db.FeeCharges
            .FirstOrDefaultAsync(
                c => c.MemberId == memberId && c.FeeTypeId == feeType.Id && c.PeriodStart == first, ct);
        if (existing is not null)
        {
            return existing;
        }

        var charge = BuildCharge(member, feeType, first, time.GetUtcNow().UtcDateTime);
        db.FeeCharges.Add(charge);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            DetachAddedCharges();
            return (await db.FeeCharges
                .FirstOrDefaultAsync(
                    c => c.MemberId == memberId && c.FeeTypeId == feeType.Id && c.PeriodStart == first, ct))
                ?? throw new InvalidOperationException("No se ha podido crear ni encontrar el cargo del mes.");
        }

        return charge;
    }

    public async Task<SuggestedMonth> SuggestMonthAsync(int memberId, DateOnly bookingDate, CancellationToken ct = default)
    {
        var (member, feeType) = await LoadRecurringAsync(memberId, ct);
        var target = RecurringFeeCalendar.TargetMonth(bookingDate, feeType.EarlyPaymentDays);

        // Solo cuentan cargos no anulados con algo pendiente.
        var charges = await ActiveMonthlyChargesAsync(memberId, feeType.Id, ct);
        var byMonth = charges.ToDictionary(c => c.PeriodStart!.Value);

        // 2. El mes objetivo, si tiene pendiente.
        if (byMonth.TryGetValue(target, out var targetCharge) && targetCharge.Pending > 0)
        {
            return new SuggestedMonth(target, targetCharge.Charge.Id, targetCharge.Pending);
        }

        // Si el objetivo no existe o ya está pagado: el pendiente más antiguo.
        var oldest = charges
            .Where(c => c.Pending > 0)
            .OrderBy(c => c.PeriodStart!.Value)
            .FirstOrDefault();
        if (oldest is not null)
        {
            return new SuggestedMonth(oldest.PeriodStart!.Value, oldest.Charge.Id, oldest.Pending);
        }

        // 4. Todo pagado: el primer mes posterior sin cargo (creándolo).
        var month = NextMissingMonth(charges.Select(c => c.PeriodStart!.Value), target);
        var created = await EnsureMonthChargeAsync(memberId, month, ct);
        return new SuggestedMonth(month, created.Id, created.Amount);
    }

    public async Task<IReadOnlyList<MonthOption>> GetMonthOptionsAsync(int memberId, DateOnly today, CancellationToken ct = default)
    {
        var (member, feeType) = await LoadRecurringAsync(memberId, ct);
        await EnsureChargesAsync(today, ct);

        var charges = await ActiveMonthlyChargesAsync(memberId, feeType.Id, ct);
        var byMonth = charges.ToDictionary(c => c.PeriodStart!.Value);

        // Pendientes ordenados de más antiguo a más nuevo.
        var options = charges
            .Where(c => c.Pending > 0)
            .OrderBy(c => c.PeriodStart!.Value)
            .Select(c => new MonthOption(
                c.PeriodStart!.Value, c.Charge.Id, c.Charge.Amount, c.Pending, Exists: true))
            .ToList();

        // Más los 2 meses siguientes sin pagar (con cargo o por crear).
        var lastPaidMonth = charges
            .OrderByDescending(c => c.PeriodStart!.Value)
            .Select(c => c.PeriodStart!.Value)
            .FirstOrDefault();
        var start = options.Count > 0
            ? options[^1].PeriodStart
            : lastPaidMonth == default
                ? RecurringFeeCalendar.FirstOfMonth(today)
                : lastPaidMonth;
        var month = start;
        var added = 0;
        while (added < 2)
        {
            month = month.AddMonths(1);
            if (byMonth.TryGetValue(month, out var known))
            {
                if (known.Pending <= 0 || options.Any(o => o.PeriodStart == month))
                {
                    continue;
                }

                options.Add(new MonthOption(month, known.Charge.Id, known.Charge.Amount, known.Pending, Exists: true));
            }
            else
            {
                // Mes sin cargo: se enseña con el importe vigente.
                var amount = member.RecurringFeeAmount ?? feeType.DefaultAmount;
                options.Add(new MonthOption(month, ChargeId: null, amount, Pending: amount, Exists: false));
            }

            added++;
        }

        return options;
    }

    public async Task<IReadOnlyList<int>> OrderChargesForAmountAsync(
        int memberId,
        DateOnly chosenMonth,
        decimal amount,
        CancellationToken ct = default)
    {
        if (amount <= 0)
        {
            throw new ArgumentException("El importe tiene que ser mayor que cero.", nameof(amount));
        }

        var chosen = RecurringFeeCalendar.FirstOfMonth(chosenMonth);
        _ = await LoadRecurringAsync(memberId, ct);
        var charge = await EnsureMonthChargeAsync(memberId, chosen, ct);

        var charges = await ActiveMonthlyChargesAsync(memberId, charge.FeeTypeId, ct);
        var byId = charges.ToDictionary(c => c.Charge.Id);
        if (!byId.TryGetValue(charge.Id, out var chosenView))
        {
            return [charge.Id];
        }

        // Primero el mes elegido, después los demás pendientes de más
        // antiguo a más nuevo; se recorta por lo que da el importe.
        var ordered = charges
            .Where(c => c.Pending > 0)
            .OrderBy(c => c.Charge.Id == charge.Id ? 0 : 1)
            .ThenBy(c => c.PeriodStart!.Value)
            .ToList();

        var result = new List<int>();
        var remaining = amount;
        foreach (var item in ordered)
        {
            if (remaining <= 0)
            {
                break;
            }

            result.Add(item.Charge.Id);
            remaining -= Math.Min(item.Pending, remaining);
        }

        return result.Count > 0 ? result : [charge.Id];
    }

    private async Task<int> EnsureMemberAsync(Core.Members.Member member, DateOnly today, CancellationToken ct)
    {
        var feeType = member.RecurringFeeType;
        if (feeType is null || !feeType.IsActive || feeType.Period != FeePeriod.Monthly)
        {
            return 0;
        }

        var start = RecurringFeeCalendar.FirstOfMonth(member.JoinedOn);
        var end = RecurringFeeCalendar.FirstOfNextMonth(today);
        if (member.LeftOn.HasValue)
        {
            var lastAllowed = RecurringFeeCalendar.FirstOfMonth(member.LeftOn.Value);
            if (lastAllowed < end)
            {
                end = lastAllowed;
            }
        }

        if (end < start)
        {
            return 0;
        }

        var existing = await db.FeeCharges
            .Where(c => c.MemberId == member.Id && c.FeeTypeId == feeType.Id
                && c.PeriodStart != null && c.PeriodStart >= start && c.PeriodStart <= end)
            .Select(c => c.PeriodStart!.Value)
            .ToListAsync(ct);
        var missing = new List<DateOnly>();
        for (var month = start; month <= end; month = month.AddMonths(1))
        {
            if (!existing.Contains(month))
            {
                missing.Add(month);
            }
        }

        if (missing.Count == 0)
        {
            return 0;
        }

        var now = time.GetUtcNow().UtcDateTime;
        foreach (var month in missing)
        {
            db.FeeCharges.Add(BuildCharge(member, feeType, month, now));
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Otra llamada creó los mismos meses a la vez: se ignora (los
            // cargos ya existen y una próxima lectura los verá).
            DetachAddedCharges();
            return 0;
        }

        return missing.Count;
    }

    private static FeeCharge BuildCharge(Core.Members.Member member, FeeType feeType, DateOnly month, DateTime? now = null)
    {
        var daysInMonth = DateTime.DaysInMonth(month.Year, month.Month);
        var dueDay = Math.Clamp(feeType.DueDay, 1, 28);
        return new FeeCharge
        {
            MemberId = member.Id,
            FeeTypeId = feeType.Id,
            Concept = RecurringFeeCalendar.ToConcept(month),
            PeriodStart = month,
            PeriodEnd = new DateOnly(month.Year, month.Month, daysInMonth),
            Amount = member.RecurringFeeAmount ?? feeType.DefaultAmount,
            DueDate = new DateOnly(month.Year, month.Month, Math.Min(dueDay, daysInMonth)),
            CreatedAtUtc = now ?? DateTime.UtcNow,
        };
    }

    private async Task<(Core.Members.Member Member, FeeType FeeType)> LoadRecurringAsync(int memberId, CancellationToken ct)
    {
        var member = await db.Members
            .Include(m => m.RecurringFeeType)
            .FirstOrDefaultAsync(m => m.Id == memberId, ct)
            ?? throw new KeyNotFoundException($"No existe el socio {memberId}.");

        var feeType = member.RecurringFeeType
            ?? throw new InvalidOperationException($"El socio {memberId} no tiene cuota mensual asignada.");

        if (!feeType.IsActive || feeType.Period != FeePeriod.Monthly)
        {
            throw new InvalidOperationException($"La cuota mensual del socio {memberId} no es válida.");
        }

        return (member, feeType);
    }

    private async Task<List<ChargeView>> ActiveMonthlyChargesAsync(int memberId, int feeTypeId, CancellationToken ct)
    {
        var charges = await db.FeeCharges
            .Include(c => c.Payments)
            .Where(c => c.MemberId == memberId && c.FeeTypeId == feeTypeId
                && c.CancelledAtUtc == null && c.PeriodStart != null)
            .ToListAsync(ct);

        return charges
            .Select(c => new ChargeView(c, c.Amount - c.Payments.Sum(p => p.Amount)))
            .ToList();
    }

    private static DateOnly NextMissingMonth(IEnumerable<DateOnly> existing, DateOnly preferred)
    {
        var set = new HashSet<DateOnly>(existing);
        if (!set.Contains(preferred))
        {
            return preferred;
        }

        var month = preferred;
        do
        {
            month = month.AddMonths(1);
        }
        while (set.Contains(month));

        return month;
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException?.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) == true
        || ex.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase);

    private void DetachAddedCharges()
    {
        foreach (var entry in db.ChangeTracker.Entries<FeeCharge>().Where(e => e.State == EntityState.Added).ToList())
        {
            entry.State = EntityState.Detached;
        }
    }

    private sealed record ChargeView(FeeCharge Charge, decimal Pending)
    {
        public DateOnly? PeriodStart => Charge.PeriodStart;
    }
}
