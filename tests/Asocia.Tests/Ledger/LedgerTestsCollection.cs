namespace Asocia.Tests.Ledger;

// Los tests del libro de caja levantan bases de datos y hosts completos. Se
// ejecutan fuera del resto de colecciones para no competir por la CPU con
// los tests de rendimiento de Revisar ingresos (que miden tiempos).
[CollectionDefinition("LedgerTests", DisableParallelization = true)]
public sealed class LedgerTestsCollection;
