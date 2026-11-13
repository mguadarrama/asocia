using System.Globalization;
using Asocia.Core.Fees;

namespace Asocia.Web.Pages.Fees;

// Etiqueta visible de un cargo mensual, cuyo Concept guardado es neutro
// («2026-03») para no congelar un idioma en la base de datos. El nombre
// del mes sale de la cultura vigente (el idioma de la asociación).
public static class MonthlyFeeLabel
{
    // «marzo 2026» / «març 2026» (minúsculas, para usar dentro de una frase).
    public static string Month(DateOnly periodStart, CultureInfo culture) =>
        RecurringFeeCalendar.FormatMonth(periodStart, culture);

    // «Marzo 2026» / «Març 2026» (con mayúscula inicial, para títulos y
    // desplegables). Si el concepto no es de un mes, se deja tal cual.
    public static string ForCharge(string concept, CultureInfo culture)
    {
        if (!RecurringFeeCalendar.TryParseConcept(concept, out var month))
        {
            return concept;
        }

        var label = Month(month, culture);
        return label.Length == 0
            ? label
            : char.ToUpper(label[0], culture) + label[1..];
    }

    public static string ForMonth(DateOnly periodStart, CultureInfo culture) =>
        ForCharge(ToConcept(periodStart), culture);

    private static string ToConcept(DateOnly periodStart) =>
        Core.Fees.RecurringFeeCalendar.ToConcept(periodStart);

    // «marzo y abril 2026» para decir qué meses cubre un ingreso.
    public static string JoinMonths(IReadOnlyList<DateOnly> months, CultureInfo culture)
    {
        if (months.Count == 0)
        {
            return "";
        }

        if (months.All(m => m.Year == months[0].Year))
        {
            var names = months.Select(m => culture.DateTimeFormat.GetMonthName(m.Month)).ToList();
            return names.Count == 1
                ? $"{names[0]} {months[0].Year}"
                : $"{string.Join(", ", names[..^1])} y {names[^1]} {months[0].Year}";
        }

        return string.Join(", ", months.Select(m => Month(m, culture)));
    }
}
