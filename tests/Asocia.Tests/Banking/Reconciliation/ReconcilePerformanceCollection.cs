using Xunit;

namespace Asocia.Tests.Banking.Reconciliation;

// Coleccion propia y no paralela para el test de rendimiento: asi no compite
// con el resto de tests del proyecto ni con los E2E que se ejecuten a la vez,
// que es lo que hacia fallar el limite de tiempo de forma aleatoria.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ReconcilePerformanceCollection
{
    public const string Name = "ReconcilePerformance";
}
