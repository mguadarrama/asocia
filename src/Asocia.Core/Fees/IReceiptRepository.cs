namespace Asocia.Core.Fees;

// Puerto de salida del agregado Receipt. Lo implementa EfReceiptRepository
// sobre el AsociaDbContext del scope; los cambios se guardan con
// IUnitOfWork. Los recibos se devuelven con seguimiento.
//
// La numeración correlativa (NextSequenceAsync) solo es segura dentro de
// una transacción de IUnitOfWork: en SQLite es de escritura desde el
// principio, así que dos emisiones no pueden leer el mismo máximo.
public interface IReceiptRepository
{
    Task<Receipt?> FindAsync(int receiptId, CancellationToken ct = default);

    Task<IReadOnlyList<Receipt>> ListByChargeAsync(int chargeId, CancellationToken ct = default);

    Task<IReadOnlyList<Receipt>> ListAllAsync(CancellationToken ct = default);

    // Siguiente secuencia del año: la mayor guardada más uno (1 si no hay).
    Task<int> NextSequenceAsync(int year, CancellationToken ct = default);

    void Add(Receipt receipt);
}
