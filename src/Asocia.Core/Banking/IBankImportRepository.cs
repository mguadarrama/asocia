namespace Asocia.Core.Banking;

// Puerto de salida del agregado BankStatementImport: el registro de cada
// fichero importado. Lo implementa EfBankImportRepository sobre el
// AsociaDbContext del scope; lo añadido se guarda con IUnitOfWork.
public interface IBankImportRepository
{
    // Importaciones anteriores del mismo fichero (por su SHA-256), de la más
    // antigua a la más nueva, sin seguimiento y con su cuenta cargada.
    Task<IReadOnlyList<BankStatementImport>> ListByFileSha256Async(
        string fileSha256, CancellationToken ct = default);

    void Add(BankStatementImport import);
}

// Puerto de lectura del historial de importaciones (lo implementa
// BankStatementImportQueryService con EF, ya proyectado para la tabla).
public interface IBankStatementImportQueryService
{
    // Historial de todas las cuentas, de la más reciente a la más antigua.
    Task<IReadOnlyList<BankStatementImportRow>> ListImportsAsync(CancellationToken ct = default);
}
