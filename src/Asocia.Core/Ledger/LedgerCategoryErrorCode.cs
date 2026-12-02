namespace Asocia.Core.Ledger;

// Codigos de error traducibles de las categorias del libro. La pagina nunca
// ensena el mensaje del servicio: elige el texto de LedgerText por codigo.
public enum LedgerCategoryErrorCode
{
    NotFound,
    NameRequired,
    NameTooLong,
    NameDuplicate,
}
