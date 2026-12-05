namespace Asocia.Core.Ledger;

// Codigos de error traducibles de la exportacion para la gestoria. La API los
// publica como ledger.export_* y React (o quien llame) elige el texto.
public enum LedgerExportErrorCode
{
    // La fecha final es anterior a la inicial.
    InvalidRange,

    // El rango supera los dos anos: no se exporta de golpe.
    RangeTooLong,
}
