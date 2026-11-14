namespace Asocia.Core.Fees;

// Un mes de cuota mensual: cargo existente (con su pendiente actual) o mes
// futuro sin cargo todavía (ChargeId null). Sirve para el desplegable «Mes».
public sealed record MonthOption(
    DateOnly PeriodStart,
    int? ChargeId,
    decimal Amount,
    decimal Pending,
    bool Exists);

// Resultado de proponer un mes para un ingreso.
public sealed record SuggestedMonth(DateOnly PeriodStart, int ChargeId, decimal PendingAmount);

// Cuotas mensuales automáticas: cada socio con RecurringFeeTypeId paga su
// importe cada mes sin que el tesorero genere nada a mano. Por dentro son
// FeeCharge normales (los usan el emparejamiento y «Quién debe qué»).
public interface IRecurringFeeService
{
    // Crea los cargos mensuales que falten: desde el mes de alta del socio
    // hasta el mes siguiente a today (por adelantado, para los que pagan
    // antes de tiempo), sin pasar del mes de baja. Idempotente y segura
    // ante llamadas concurrentes (la violación del índice único se ignora).
    // Devuelve cuántos cargos ha creado.
    Task<int> EnsureChargesAsync(DateOnly today, CancellationToken ct = default);

    // Crea el cargo de ese mes para el socio si aún no existe (con el
    // importe vigente) y lo devuelve.
    Task<FeeCharge> EnsureMonthChargeAsync(int memberId, DateOnly periodStart, CancellationToken ct = default);

    // Elige el mes por defecto para un ingreso con fecha bookingDate:
    // el mes del pago, salvo que caiga en los últimos EarlyPaymentDays días
    // del mes (entonces el siguiente); si ese mes ya está pagado, el
    // pendiente más antiguo; si no hay ninguno pendiente, el primer mes
    // posterior sin cargo (creándolo). Con amount (el importe del
    // movimiento), un ingreso que cubre más de un mes y llega con atrasos
    // empieza por el pendiente más antiguo; con null se comporta como
    // siempre (el cobro en efectivo no conoce el importe hasta escribirlo).
    Task<SuggestedMonth> SuggestMonthAsync(
        int memberId, DateOnly bookingDate, decimal? amount = null, CancellationToken ct = default);

    // Meses para el desplegable «Mes»: el mes de referencia del movimiento y
    // los 6 anteriores (sin pasar del alta), más los pendientes más antiguos
    // y el sugerido si es futuro. amount solo decide cuál sale como
    // sugerido. No genera cargos: quien llama ya lo ha hecho una vez por
    // petición; los meses sin cargo salen con Exists=false y el cargo se
    // crea al confirmar.
    Task<IReadOnlyList<MonthOption>> GetMonthOptionsAsync(
        int memberId, DateOnly bookingDate, decimal? amount = null, CancellationToken ct = default);

    // Ordena los cargos para asignar un ingreso con el mes elegido: primero
    // el mes elegido y después los demás pendientes de más antiguo a más
    // nuevo, recortando por lo que da el importe (lo que sobra lo trata el
    // flujo normal de pago de más con allowOverpayment).
    Task<IReadOnlyList<int>> OrderChargesForAmountAsync(
        int memberId,
        DateOnly chosenMonth,
        decimal amount,
        CancellationToken ct = default);
}

// Calendario de cuotas mensuales: función pura (sin base de datos) para
// poder probarla sin infraestructura.
public static class RecurringFeeCalendar
{
    public static string ToConcept(DateOnly periodStart) =>
        periodStart.ToString("yyyy-MM");

    public static bool TryParseConcept(string concept, out DateOnly periodStart)
    {
        periodStart = default;
        if (concept.Length != 7 || concept[4] != '-')
        {
            return false;
        }

        if (!int.TryParse(concept.AsSpan(0, 4), out var year)
            || !int.TryParse(concept.AsSpan(5, 2), out var month)
            || month is < 1 or > 12)
        {
            return false;
        }

        periodStart = new DateOnly(year, month, 1);
        return true;
    }

    // Mes objetivo de un pago: el mes de bookingDate, salvo que el pago
    // caiga en los últimos earlyPaymentDays días del mes, en cuyo caso es
    // el mes siguiente (se paga por adelantado). Con 0 nunca se adelanta.
    public static DateOnly TargetMonth(DateOnly bookingDate, int earlyPaymentDays)
    {
        if (earlyPaymentDays <= 0)
        {
            return new DateOnly(bookingDate.Year, bookingDate.Month, 1);
        }

        var daysInMonth = DateTime.DaysInMonth(bookingDate.Year, bookingDate.Month);
        return bookingDate.Day > daysInMonth - earlyPaymentDays
            ? FirstOfNextMonth(bookingDate)
            : new DateOnly(bookingDate.Year, bookingDate.Month, 1);
    }

    public static DateOnly FirstOfMonth(DateOnly date) =>
        new(date.Year, date.Month, 1);

    public static DateOnly FirstOfNextMonth(DateOnly date) =>
        FirstOfMonth(date).AddMonths(1);

    // «marzo 2026» / «març 2026»: el nombre del mes sale de la cultura
    // vigente (el idioma de la asociación), sin «de» intermedio.
    public static string FormatMonth(DateOnly periodStart, System.Globalization.CultureInfo culture)
    {
        var name = culture.DateTimeFormat.GetMonthName(periodStart.Month);
        return $"{name} {periodStart.Year}";
    }
}
