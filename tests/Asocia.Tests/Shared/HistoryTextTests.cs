using Asocia.Web.Infrastructure.Web;

namespace Asocia.Tests.Shared;

// Tarea 056: las entradas del historial que guardan una fecha ISO en Details
// se muestran con el formato unico de la interfaz (dd/mm/aaaa), sin tocar lo
// que ya hay guardado en la base de datos.
public sealed class HistoryTextTests
{
    [Fact]
    public void FormatDates_OneIsoDate_UsesTheAppFormat()
    {
        Assert.Equal("01/08/2025", HistoryText.FormatDates("2025-08-01"));
    }

    [Fact]
    public void FormatDates_TwoIsoDates_ChangesBoth()
    {
        Assert.Equal(
            "Cambio de baja: 10/02/2027 → 15/03/2027; Voluntary",
            HistoryText.FormatDates("Cambio de baja: 2027-02-10 → 2027-03-15; Voluntary"));
    }

    [Fact]
    public void FormatDates_WithoutDates_LeavesTheTextUntouched()
    {
        const string text = "Solo los nombres de los campos, nunca los valores";

        Assert.Equal(text, HistoryText.FormatDates(text));
    }

    [Fact]
    public void FormatDates_ImpossibleDate_LeavesItUntouched()
    {
        Assert.Equal("2025-13-40", HistoryText.FormatDates("2025-13-40"));
    }

    [Fact]
    public void FormatDates_NumberThatIsNotADate_DoesNotChange()
    {
        Assert.Equal("12345", HistoryText.FormatDates("12345"));
    }

    [Fact]
    public void FormatDates_NullOrEmpty_IsSafe()
    {
        Assert.Equal(string.Empty, HistoryText.FormatDates(null));
        Assert.Equal(string.Empty, HistoryText.FormatDates(""));
    }
}
