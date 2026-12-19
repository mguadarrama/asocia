namespace Asocia.Core.Banking;

// Textos del ordenante de un movimiento: lo que compara el alias aprendido.
public sealed record BankMovementText(string Movement, string Details);

// Puerto de salida del agregado BankTransaction (un movimiento del banco).
// Lo implementa EfBankMovementRepository sobre el AsociaDbContext del scope,
// así que lo que carga y marca se guarda con IUnitOfWork junto con lo de los
// demás repositorios (y dentro de la transacción abierta, si la hay). Los
// movimientos se devuelven con seguimiento.
public interface IBankMovementRepository
{
    Task<BankTransaction?> FindAsync(int transactionId, CancellationToken ct = default);

    // Ingresos sin revisar de la cuenta, de más antiguo a más nuevo (por
    // fecha contable y después por id).
    Task<IReadOnlyList<BankTransaction>> ListUnreviewedIncomesAsync(
        int bankAccountId, CancellationToken ct = default);

    // De las huellas pedidas, las que la cuenta ya tiene guardadas.
    Task<IReadOnlySet<string>> ListKnownFingerprintsAsync(
        int bankAccountId, IReadOnlyCollection<string> fingerprints, CancellationToken ct = default);

    // Textos de los movimientos emparejados (Matched), salvo
    // exceptTransactionId, que tienen algún pago de una deuda del socio.
    Task<IReadOnlyList<BankMovementText>> ListMatchedTextsForMemberAsync(
        int memberId, int exceptTransactionId, CancellationToken ct = default);

    void AddRange(IEnumerable<BankTransaction> transactions);
}
