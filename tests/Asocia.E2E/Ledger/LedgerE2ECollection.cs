namespace Asocia.E2E.Ledger;

// El flujo del libro de caja abre su propio navegador y servidor. Se ejecuta
// fuera del resto de colecciones para no cargar los E2E del banco, que
// dependen de tiempos de navegacion sin JavaScript.
[CollectionDefinition("LedgerE2E", DisableParallelization = true)]
public sealed class LedgerE2ECollection;
