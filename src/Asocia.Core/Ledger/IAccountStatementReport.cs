namespace Asocia.Core.Ledger;

// Informe «Estado de cuentas»: el banco y la caja juntos entre dos fechas,
// con los saldos iniciales y finales, un resumen por mes, los totales por
// categoria del periodo y el detalle de cada mes. Es de solo lectura.
public interface IAccountStatementReport
{
    // from y to son inclusivos. Lanza ArgumentException si to < from.
    Task<AccountStatementReport> BuildAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default);
}
