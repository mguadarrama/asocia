namespace Asocia.Core.Ledger;

// El servicio de categorias no devuelve mensajes de error (irian en un solo
// idioma): lanza esta excepcion con el codigo y la pagina lo traduce.
// Extiende InvalidOperationException para que «operacion no valida» siga
// capturandose donde no hace falta el detalle; el contrato es el codigo.
public sealed class LedgerCategoryException(LedgerCategoryErrorCode code, string message)
    : InvalidOperationException(message)
{
    public LedgerCategoryErrorCode Code { get; } = code;
}
