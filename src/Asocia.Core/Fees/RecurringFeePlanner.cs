namespace Asocia.Core.Fees;

// Entrada inmutable del planificador: un cargo mensual con su pendiente
// ya calculado. Sirve tanto para cargos existentes como para el mes
// sugerido aún sin crear (la página lo muestra con Exists=false y el
// cargo se crea al confirmar).
public sealed record MonthlyChargeInput(DateOnly PeriodStart, int? ChargeId, decimal Amount, decimal Pending);

// Mes propuesto para un ingreso, sin tocar la base de datos: ChargeId es
// null cuando el mes aún no tiene cargo (se crea al confirmar).
public sealed record PlannedSuggestion(DateOnly PeriodStart, int? ChargeId, decimal PendingAmount);

// Parte del reparto de un ingreso: cuánto de cada mes cubre.
public sealed record PlannedPayment(DateOnly PeriodStart, int? ChargeId, decimal PayAmount);

// Lógica pura de cuotas mensuales (sin base de datos): la página de
// Revisar ingresos la usa directamente sobre una foto cargada una sola
// vez, y el servicio la reutiliza para escribir. Así el GET no hace
// consultas por fila.
public static class RecurringFeePlanner
{
    // Elige el mes por defecto para un ingreso con fecha bookingDate:
    // el mes del pago, salvo que caiga en los últimos earlyPaymentDays días
    // del mes (entonces el siguiente); si ese mes ya está pagado, el
    // pendiente más antiguo; si no hay ninguno pendiente, el primer mes
    // posterior sin cargo.
    public static PlannedSuggestion Suggest(
        DateOnly bookingDate,
        int earlyPaymentDays,
        IReadOnlyList<MonthlyChargeInput> charges,
        decimal currentAmount)
    {
        var target = RecurringFeeCalendar.TargetMonth(bookingDate, earlyPaymentDays);

        var targetCharge = charges.FirstOrDefault(c => c.PeriodStart == target);
        if (targetCharge is not null && targetCharge.Pending > 0)
        {
            return new PlannedSuggestion(target, targetCharge.ChargeId, targetCharge.Pending);
        }

        var oldest = charges
            .Where(c => c.Pending > 0)
            .OrderBy(c => c.PeriodStart)
            .FirstOrDefault();
        if (oldest is not null)
        {
            return new PlannedSuggestion(oldest.PeriodStart, oldest.ChargeId, oldest.Pending);
        }

        var month = NextMissingMonth(charges.Select(c => c.PeriodStart), target);
        return new PlannedSuggestion(month, ChargeId: null, currentAmount);
    }

    // Ordena los cargos para asignar un ingreso con el mes elegido: primero
    // el mes elegido y después los demás pendientes de más antiguo a más
    // nuevo, recortando por lo que da el importe (lo que sobra lo trata el
    // flujo normal de pago de más con allowOverpayment).
    public static IReadOnlyList<PlannedPayment> PlanPayments(
        DateOnly chosenMonth,
        decimal amount,
        IReadOnlyList<MonthlyChargeInput> pending,
        decimal currentAmount)
    {
        if (amount <= 0)
        {
            throw new ArgumentException("El importe tiene que ser mayor que cero.", nameof(amount));
        }

        var chosen = RecurringFeeCalendar.FirstOfMonth(chosenMonth);
        var chosenEntry = pending.FirstOrDefault(c => c.PeriodStart == chosen)
            ?? new MonthlyChargeInput(chosen, ChargeId: null, currentAmount, currentAmount);

        var ordered = pending
            .Where(c => c.PeriodStart != chosen && c.Pending > 0)
            .OrderBy(c => c.PeriodStart)
            .Prepend(chosenEntry)
            .ToList();

        var result = new List<PlannedPayment>();
        var remaining = amount;
        foreach (var item in ordered)
        {
            if (remaining <= 0 || item.Pending <= 0)
            {
                continue;
            }

            var pay = Math.Min(item.Pending, remaining);
            result.Add(new PlannedPayment(item.PeriodStart, item.ChargeId, pay));
            remaining -= pay;
        }

        return result.Count > 0
            ? result
            : [new PlannedPayment(chosen, chosenEntry.ChargeId, 0)];
    }

    // Meses para el desplegable «Mes»: los pendientes del socio más los 2
    // meses siguientes sin pagar (con cargo o por crear, con Exists=false).
    public static IReadOnlyList<MonthOption> Options(
        IReadOnlyList<MonthlyChargeInput> charges,
        decimal currentAmount,
        DateOnly today)
    {
        var options = charges
            .Where(c => c.Pending > 0)
            .OrderBy(c => c.PeriodStart)
            .Select(c => new MonthOption(c.PeriodStart, c.ChargeId, c.Amount, c.Pending, Exists: c.ChargeId.HasValue))
            .ToList();

        var byMonth = charges.ToDictionary(c => c.PeriodStart);
        var lastKnown = charges
            .OrderByDescending(c => c.PeriodStart)
            .Select(c => c.PeriodStart)
            .FirstOrDefault();
        var start = options.Count > 0
            ? options[^1].PeriodStart
            : lastKnown == default
                ? RecurringFeeCalendar.FirstOfMonth(today)
                : lastKnown;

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

                options.Add(new MonthOption(month, known.ChargeId, known.Amount, known.Pending, Exists: known.ChargeId.HasValue));
            }
            else
            {
                options.Add(new MonthOption(month, ChargeId: null, currentAmount, Pending: currentAmount, Exists: false));
            }

            added++;
        }

        return options;
    }

    public static DateOnly NextMissingMonth(IEnumerable<DateOnly> existing, DateOnly preferred)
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
}
