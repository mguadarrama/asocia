namespace Asocia.Core.Ledger;

// Error de negocio de una caja de efectivo, con codigo traducible. Extiende
// InvalidOperationException para que «operacion no valida» siga
// capturandose donde no hace falta el detalle.
public sealed class CashAccountException(CashAccountErrorCode code, string message)
    : InvalidOperationException(message)
{
    public CashAccountErrorCode Code { get; } = code;
}
