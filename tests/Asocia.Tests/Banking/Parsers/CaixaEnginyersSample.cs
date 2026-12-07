using System.Globalization;
using System.Text;

namespace Asocia.Tests.Banking.Parsers;

// Invented Caixa d'Enginyers statement: the export is HTML encoded in
// windows-1252, with an empty first cell in every row. The data is fake
// (AGENTS.md, section 4); no real statement is copied anywhere.
public static class CaixaEnginyersSample
{
    public const string Iban = "ES0000000000000000000001";

    private static readonly CultureInfo Spanish = new("es-ES");

    static CaixaEnginyersSample()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    // Builds a coherent statement: each balance is the previous one plus
    // the amount (the file lists the movements oldest first).
    public static byte[] Build(
        decimal openingBalance,
        params (DateOnly Booking, DateOnly Value, string Concept, decimal Amount)[] movements)
    {
        var balance = openingBalance;
        var rows = new List<string[]>();
        foreach (var movement in movements)
        {
            balance += movement.Amount;
            rows.Add(
            [
                movement.Booking.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                movement.Concept,
                movement.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                Money(movement.Amount),
                Money(balance),
            ]);
        }

        return Encode(Html(rows));
    }

    // Rows are [booking date, concept, value date, amount, balance].
    public static byte[] BuildWithBalances(IEnumerable<string[]> movementRows) =>
        Encode(Html(movementRows));

    public static string Money(decimal value) => value.ToString("#,##0.00", Spanish);

    public static string Html(IEnumerable<string[]> movementRows)
    {
        var builder = new StringBuilder();
        builder.Append('\n').Append('\n');
        builder.Append("<html xmlns:o=\"urn:schemas-microsoft-com:office:office\">\n");
        builder.Append("<head>\n");
        builder.Append("<meta http-equiv=\"Content-Type\" content=\"text/html; charset=windows-1252\">\n");
        builder.Append("<meta name=\"ProgId\" content=\"Excel.Sheet\">\n");
        builder.Append("</head>\n<body link=\"#0000ff\">\n<table>\n");
        builder.Append("<tr><td></td><td>Número de compte</td><td>")
            .Append(Iban)
            .Append("&nbsp; (COMPTE CORRENT)</td></tr>\n");
        builder.Append("<tr><td></td><td>Titulars</td><td>Associació Exemple</td></tr>\n");
        builder.Append("<tr><td></td><td>Saldo</td><td>").Append(Money(1000m)).Append("</td></tr>\n");
        builder.Append("<tr><td></td><td>Data des de</td><td>01/01/2027</td></tr>\n");
        builder.Append("<tr><td></td><td>Data fins a</td><td>28/02/2027</td></tr>\n");
        builder.Append("<tr><td></td><td></td><td></td></tr>\n");
        builder.Append("<tr><td></td><td>DATA D'OPERACIÓ</td><td>CONCEPTE</td>")
            .Append("<td>DATA VALOR</td><td>IMPORT</td><td>SALDO</td></tr>\n");
        foreach (var row in movementRows)
        {
            builder.Append("<tr><td></td>");
            foreach (var cell in row)
            {
                builder.Append("<td>").Append(cell).Append("</td>");
            }

            builder.Append("</tr>\n");
        }

        builder.Append("<tr><td></td><td></td><td></td><td></td><td></td><td></td></tr>\n");
        builder.Append("</table>\n</body>\n</html>\n");
        return builder.ToString();
    }

    private static byte[] Encode(string html) =>
        Encoding.GetEncoding(1252).GetBytes(html);
}
