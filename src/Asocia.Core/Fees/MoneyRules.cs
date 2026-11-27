namespace Asocia.Core.Fees;

// Reglas de importes de dinero. La base de datos guarda céntimos enteros,
// así que un importe con más de dos decimales se redondearía en silencio
// (0,004 € acabaría en 0,00 €): se rechaza antes de escribir nada.
public static class MoneyRules
{
    public static bool HasMoreThanTwoDecimals(decimal amount) =>
        decimal.Round(amount, 2) != amount;
}
