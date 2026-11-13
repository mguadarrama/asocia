using Asocia.Core.Banking;

namespace Asocia.Core.Ledger;

// Normalizacion de las claves de una regla. Reutiliza la misma que la huella
// de los movimientos (mayusculas sin acentos y espacios repetidos juntos),
// para que dos textos que el banco escribe distinto coincidan.
public static class CategoryRuleKeys
{
    public static string Movement(BankTransaction transaction) =>
        TransactionFingerprint.Normalize(transaction.Movement);

    // null cuando Mes dades esta vacio: no distingue nada y la regla pasa a
    // mirar solo Moviment.
    public static string? Details(BankTransaction transaction)
    {
        var details = TransactionFingerprint.Normalize(transaction.Details);
        return details.Length == 0 ? null : details;
    }
}
