using System.Globalization;

namespace Asocia.Web.Infrastructure.Web;

// Formato unico de las fechas de la interfaz: dia/mes/ano, tanto en
// castellano como en catalan y con independencia del idioma del navegador o
// de la cultura del servidor. Todo lo que muestra o interpreta una fecha pasa
// por aqui; ninguna vista usa ToString("d") ni formatos culturales.
public static class DateText
{
    public const string DateFormat = "dd/MM/yyyy";

    public const string DateTimeFormat = "dd/MM/yyyy HH:mm";

    // Patron HTML del campo de texto: acepta 1 o 2 digitos de dia y mes, para
    // que tambien valga lo que se escribe a mano sin ceros.
    public const string InputPattern = @"\d{1,2}/\d{1,2}/\d{4}";

    // Formatos que entiende el binder: dd/mm/aaaa (con o sin ceros) y el
    // aaaa-mm-dd de los enlaces y las pruebas anteriores.
    private static readonly string[] AcceptedFormats = ["d/M/yyyy", "dd/MM/yyyy", "yyyy-MM-dd"];

    public static string Format(DateOnly value) =>
        value.ToString(DateFormat, CultureInfo.InvariantCulture);

    public static string? Format(DateOnly? value) =>
        value.HasValue ? Format(value.Value) : null;

    // Un instante ya convertido a la hora de la asociacion (LocalTime): se
    // muestra con dia, mes, ano, hora y minutos.
    public static string Format(DateTime value) =>
        value.ToString(DateTimeFormat, CultureInfo.InvariantCulture);

    public static string? Format(DateTime? value) =>
        value.HasValue ? Format(value.Value) : null;

    public static bool TryParse(string? text, out DateOnly value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return DateOnly.TryParseExact(
            text.Trim(),
            AcceptedFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out value);
    }
}
