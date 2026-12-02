namespace Asocia.Core.Ledger;

// Codigos de error traducibles de las cajas de efectivo.
public enum CashAccountErrorCode
{
    NotFound,
    NameRequired,
    NameTooLong,
    NameDuplicate,
    OpeningDateRequired,
}
