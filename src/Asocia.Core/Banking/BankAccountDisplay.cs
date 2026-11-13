namespace Asocia.Core.Banking;

// Presentacion de cuentas bancarias. El IBAN completo solo se muestra en la
// ficha de la cuenta; en las listas sale enmascarado ("ES•• •••• … 1234").
public static class BankAccountDisplay
{
    public static string MaskIban(string iban)
    {
        ArgumentNullException.ThrowIfNull(iban);

        var compact = new string(iban.Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (compact.Length < 8)
        {
            return "••••";
        }

        return $"{compact[..2]}•• •••• … {compact[^4..]}";
    }
}
