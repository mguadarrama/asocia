using Asocia.Core.Fees;
using Asocia.Infrastructure.Members;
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
        // Una cuenta técnica no es socio y nunca tiene cuota mensual.
        var members = await db.Members
            .OnlyRealMembers()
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
        EnsureInsideMembership(member, first);

        // El mes puede existir con otro tipo (antes se cambió el tipo de
        // cuota): se devuelve el que hay, sin duplicarlo.
        var existing = await db.FeeCharges
            .FirstOrDefaultAsync(
                c => c.MemberId == memberId && c.IsRecurring && c.PeriodStart == first, ct);
        if (existing is not null)
        {
            if (IsCancelledByLeave(existing))
            {
                existing.CancelledAtUtc = null;
                existing.CancelReason = null;
                await db.SaveChangesAsync(ct);
            }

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
                    c => c.MemberId == memberId && c.IsRecurring && c.PeriodStart == first, ct))
                ?? throw new InvalidOperationException("No se ha podido crear ni encontrar el cargo del mes.");
        }

        return charge;
    }

    public async Task<SuggestedMonth> SuggestMonthAsync(
        int memberId, DateOnly bookingDate, decimal? amount = null, CancellationToken ct = default)
    {
        var (member, feeType) = await LoadRecurringAsync(memberId, ct);

        // Solo cuentan cargos no anulados con algo pendiente.
        var charges = await ActiveMonthlyChargesAsync(memberId, ct);
        var planned = RecurringFeePlanner.Suggest(
            bookingDate,
            feeType.EarlyPaymentDays,
            charges.Select(c => new MonthlyChargeInput(c.PeriodStart!.Value, c.Charge.Id, c.Charge.Amount, c.Pending)).ToList(),
            member.RecurringFeeAmount ?? feeType.DefaultAmount,
            amount);

        // El mes propuesto siempre tiene cargo al confirmar: si aún no
        // existe, se crea aquí (en el GET la página solo lo enseña).
        var chargeId = planned.ChargeId
            ?? (await EnsureMonthChargeAsync(memberId, planned.PeriodStart, ct)).Id;
        return new SuggestedMonth(planned.PeriodStart, chargeId, planned.PendingAmount);
    }

    public async Task<IReadOnlyList<MonthOption>> GetMonthOptionsAsync(
        int memberId, DateOnly bookingDate, decimal? amount = null, CancellationToken ct = default)
    {
        // No genera cargos: quien llama ya lo ha hecho una vez por petición
        // (la página) o se crean al confirmar. Los meses sin cargo salen
        // con Exists=false.
        var (member, feeType) = await LoadRecurringAsync(memberId, ct);

        var charges = await ActiveMonthlyChargesAsync(memberId, ct);
        return RecurringFeePlanner.Options(
            charges.Select(c => new MonthlyChargeInput(c.PeriodStart!.Value, c.Charge.Id, c.Charge.Amount, c.Pending)).ToList(),
            member.RecurringFeeAmount ?? feeType.DefaultAmount,
            bookingDate,
            feeType.EarlyPaymentDays,
            member.JoinedOn,
            amount);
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

        var charges = await ActiveMonthlyChargesAsync(memberId, ct);
        var planned = RecurringFeePlanner.PlanPayments(
            chosen,
            amount,
            charges.Select(c => new MonthlyChargeInput(c.PeriodStart!.Value, c.Charge.Id, c.Charge.Amount, c.Pending)).ToList(),
            charge.Amount);

        return planned
            .Where(p => p.ChargeId.HasValue)
            .Select(p => p.ChargeId!.Value)
            .ToList() is { Count: > 0 } ids
            ? ids
            : [charge.Id];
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

        // Cualquier cuota mensual recurrente del socio cuenta, sea del tipo
        // que sea: cambiar de tipo no puede duplicar un mes ya existente.
        // Las anuladas también cuentan (no se recrean), salvo las que anuló
        // la baja, que se rehabilitan si el mes vuelve a estar dentro del
        // periodo de alta.
        var rows = await db.FeeCharges
            .Where(c => c.MemberId == member.Id && c.IsRecurring
                && c.PeriodStart != null && c.PeriodStart >= start && c.PeriodStart <= end)
            .ToListAsync(ct);

        var activeMonths = rows
            .Where(c => c.CancelledAtUtc is null)
            .Select(c => c.PeriodStart!.Value)
            .ToHashSet();
        foreach (var row in rows.Where(IsCancelledByLeave))
        {
            if (activeMonths.Add(row.PeriodStart!.Value))
            {
                row.CancelledAtUtc = null;
                row.CancelReason = null;
                await db.SaveChangesAsync(ct);
            }
        }

        var existing = rows.Select(c => c.PeriodStart!.Value).ToHashSet();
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
            IsRecurring = true,
        };
    }

    private async Task<(Core.Members.Member Member, FeeType FeeType)> LoadRecurringAsync(int memberId, CancellationToken ct)
    {
        var member = await db.Members
            .Include(m => m.RecurringFeeType)
            .FirstOrDefaultAsync(m => m.Id == memberId, ct)
            ?? throw new KeyNotFoundException($"No existe el socio {memberId}.");

        // Una cuenta técnica no puede tener cuotas: si alguien lo intenta
        // (un cargo manual o una confirmación con un id manipulado), es un
        // error y no un socio sin cuota.
        if (member.IsSystemAccount)
        {
            throw new InvalidOperationException(
                $"La cuenta técnica {memberId} no puede tener cuotas.");
        }

        var feeType = member.RecurringFeeType
            ?? throw new InvalidOperationException($"El socio {memberId} no tiene cuota mensual asignada.");

        if (!feeType.IsActive || feeType.Period != FeePeriod.Monthly)
        {
            throw new InvalidOperationException($"La cuota mensual del socio {memberId} no es válida.");
        }

        return (member, feeType);
    }

    private async Task<List<ChargeView>> ActiveMonthlyChargesAsync(int memberId, CancellationToken ct)
    {
        var charges = await db.FeeCharges
            .Include(c => c.Payments)
            .Where(c => c.MemberId == memberId && c.IsRecurring
                && c.CancelledAtUtc == null && c.PeriodStart != null)
            .ToListAsync(ct);

        return charges
            .Select(c => new ChargeView(c, c.Amount - c.Payments.Sum(p => p.Amount)))
            .ToList();
    }

    // Un mes fuera del periodo de alta no se puede asegurar: ni antes del
    // alta ni después de la baja. El mes de la baja sí cuenta.
    private static void EnsureInsideMembership(Core.Members.Member member, DateOnly month)
    {
        var start = RecurringFeeCalendar.FirstOfMonth(member.JoinedOn);
        var end = member.LeftOn.HasValue
            ? RecurringFeeCalendar.FirstOfMonth(member.LeftOn.Value)
            : (DateOnly?)null;
        if (month < start || (end.HasValue && month > end.Value))
        {
            throw new FeeChargeOutsideMembershipException(member.Id, month);
        }
    }

    private static bool IsCancelledByLeave(FeeCharge charge) =>
        charge.CancelledAtUtc is not null
        && string.Equals(charge.CancelReason, FeeCancelReasons.AfterLeave, StringComparison.Ordinal);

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
