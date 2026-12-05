namespace Asocia.Core.Ledger;

// Error de negocio de la exportacion contable, con codigo traducible. Extiende
// InvalidOperationException para que «operacion no valida» siga capturandose
// donde no hace falta el detalle; el contrato es el codigo.
public sealed class LedgerExportException(LedgerExportErrorCode code, string message)
    : InvalidOperationException(message)
{
    public LedgerExportErrorCode Code { get; } = code;
}
