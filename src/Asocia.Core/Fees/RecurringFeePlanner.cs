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
    //
    // Con amount (el importe del movimiento), un ingreso que cubre más de
    // un mes y llega con atrasos empieza por el pendiente más antiguo, para
    // que el reparto siga el orden cronológico: un socio que debe febrero a
    // mayo y transfiere el importe de los cuatro meses el 3 de junio salda
    // febrero a mayo, no junio primero. Sin amount (o con un pago de un solo
    // mes) se mantiene el mes de referencia.
    public static PlannedSuggestion Suggest(
        DateOnly bookingDate,
        int earlyPaymentDays,
        IReadOnlyList<MonthlyChargeInput> charges,
        decimal currentAmount,
        decimal? amount = null)
    {
        var target = RecurringFeeCalendar.TargetMonth(bookingDate, earlyPaymentDays);

        var targetCharge = charges.FirstOrDefault(c => c.PeriodStart == target);
        // El mes de referencia puede no tener fila todavía: cuenta como una
        // cuota virtual con el importe vigente, tanto al comparar como al
        // elegir.
        var targetPending = targetCharge?.Pending ?? currentAmount;
        if (amount.HasValue && amount.Value > targetPending)
        {
            var oldestEarlier = charges
                .Where(c => c.Pending > 0 && c.PeriodStart < target)
                .OrderBy(c => c.PeriodStart)
                .FirstOrDefault();
            if (oldestEarlier is not null)
            {
                return new PlannedSuggestion(oldestEarlier.PeriodStart, oldestEarlier.ChargeId, oldestEarlier.Pending);
            }
        }

        if (targetCharge is not null && targetCharge.Pending > 0)
        {
            return new PlannedSuggestion(target, targetCharge.ChargeId, targetCharge.Pending);
        }

        if (targetCharge is null)
        {
            return new PlannedSuggestion(target, ChargeId: null, currentAmount);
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

    // Meses para el desplegable «Mes»: el mes de referencia del movimiento
    // (TargetMonth de bookingDate) y los 6 anteriores (sin pasar del mes de
    // alta), más todos los pendientes más antiguos y, como excepción, el
    // mes sugerido si es posterior a la referencia (todo pagado). Nunca hay
    // futuros salvo esa excepción. Los meses pagados se incluyen (con
    // Pending 0) para mostrarlos deshabilitados; los meses sin cargo salen
    // con Exists=false y el cargo se crea al confirmar. amount (el importe
    // del movimiento) solo decide cuál sale como sugerido.
    public static IReadOnlyList<MonthOption> Options(
        IReadOnlyList<MonthlyChargeInput> charges,
        decimal currentAmount,
        DateOnly bookingDate,
        int earlyPaymentDays,
        DateOnly joinedOn,
        decimal? amount = null)
    {
        var reference = RecurringFeeCalendar.TargetMonth(bookingDate, earlyPaymentDays);
        reference = RecurringFeeCalendar.FirstOfMonth(reference);
        var suggested = Suggest(bookingDate, earlyPaymentDays, charges, currentAmount, amount).PeriodStart;
        var joinedStart = RecurringFeeCalendar.FirstOfMonth(joinedOn);

        var windowStart = reference.AddMonths(-6);
        if (windowStart < joinedStart)
        {
            windowStart = joinedStart;
        }

        var months = new SortedSet<DateOnly>();
        if (windowStart <= reference)
        {
            for (var m = windowStart; m <= reference; m = m.AddMonths(1))
            {
                months.Add(m);
            }
        }

        foreach (var c in charges)
        {
            if (c.Pending > 0 && c.PeriodStart < windowStart && c.PeriodStart >= joinedStart)
            {
                months.Add(RecurringFeeCalendar.FirstOfMonth(c.PeriodStart));
            }
        }

        if (suggested > reference)
        {
            months.Add(RecurringFeeCalendar.FirstOfMonth(suggested));
        }

        if (months.Count == 0)
        {
            months.Add(RecurringFeeCalendar.FirstOfMonth(suggested));
        }

        var byMonth = charges
            .GroupBy(c => RecurringFeeCalendar.FirstOfMonth(c.PeriodStart))
            .ToDictionary(g => g.Key, g => g.First());
        var options = new List<MonthOption>();
        foreach (var month in months)
        {
            if (month > reference && month != RecurringFeeCalendar.FirstOfMonth(suggested))
            {
                continue;
            }

            if (byMonth.TryGetValue(month, out var known))
            {
                options.Add(new MonthOption(month, known.ChargeId, known.Amount, known.Pending, Exists: known.ChargeId.HasValue));
            }
            else
            {
                options.Add(new MonthOption(month, ChargeId: null, currentAmount, Pending: currentAmount, Exists: false));
            }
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
