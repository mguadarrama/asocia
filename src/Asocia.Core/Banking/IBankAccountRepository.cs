namespace Asocia.Core.Banking;

// Puerto de salida del agregado BankAccount. Lo implementa
// EfBankAccountRepository sobre el AsociaDbContext del scope. Las cuentas se
// devuelven con seguimiento y se guardan con IUnitOfWork.
public interface IBankAccountRepository
{
    Task<BankAccount?> FindAsync(int accountId, CancellationToken ct = default);

    // La cuenta con ese IBAN, ya normalizado (sin espacios y en mayúsculas).
    Task<BankAccount?> FindByIbanAsync(string normalizedIban, CancellationToken ct = default);

    void Add(BankAccount account);
}

// Puerto de lectura de las cuentas (lo implementa BankAccountQueryService
// con EF): listas con el IBAN enmascarado y la ficha completa.
public interface IBankAccountQueryService
{
    // Todas las cuentas, ordenadas por nombre, con el IBAN enmascarado.
    Task<IReadOnlyList<BankAccountSummary>> ListAsync(CancellationToken ct = default);

    // Ficha completa de una cuenta. Null si no existe.
    Task<BankAccountDetails?> GetAsync(int accountId, CancellationToken ct = default);
}
