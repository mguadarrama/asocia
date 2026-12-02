namespace Asocia.Core.Ledger;

// Codigos de error traducibles: la pagina nunca ensena el mensaje del
// servicio, elige el texto de LedgerText por codigo.
public enum CategorizationErrorCode
{
    TransactionNotFound,
    TransactionNotClassifiable,
    CategoryNotFound,
    CategoryInactive,
    CategoryKindMismatch,
    RuleNotFound,
}
