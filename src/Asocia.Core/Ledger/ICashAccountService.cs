namespace Asocia.Core.Ledger;

// Datos de alta y edicion de una caja de efectivo. El nombre es unico y de
// 100 caracteres como maximo.
public sealed record CashAccountCommand(
    string Name,
    decimal OpeningBalance,
    DateOnly OpeningDate,
    bool IsActive);

// Caja de lectura, sin entidad de EF ni seguimiento.
public sealed record CashAccountItem(
    int Id,
    string Name,
    decimal OpeningBalance,
    DateOnly OpeningDate,
    bool IsActive)
{
    public static CashAccountItem From(CashAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return new CashAccountItem(
            account.Id,
            account.Name,
            account.OpeningBalance,
            account.OpeningDate,
            account.IsActive);
    }
}

// Una fila del listado: la caja y su saldo actual (saldo inicial mas sus
// apuntes).
public sealed record CashAccountRow(CashAccountItem Account, decimal Balance);

// Cajas de efectivo de la asociacion. Los errores de negocio lanzan
// CashAccountException con su codigo; un importe con mas de dos decimales
// sigue dando ArgumentException (regla de dinero compartida).
public interface ICashAccountService
{
    // Todas las cajas por nombre, con su saldo actual en una sola consulta
    // de sumas.
    Task<IReadOnlyList<CashAccountRow>> ListAsync(CancellationToken ct = default);

    // Una caja para el formulario de edicion. Null si no existe.
    Task<CashAccountItem?> GetAsync(int id, CancellationToken ct = default);

    // Crea la caja. NameRequired, NameTooLong, NameDuplicate,
    // OpeningDateRequired.
    Task<CashAccountItem> CreateAsync(
        CashAccountCommand command, CancellationToken ct = default);

    // Actualiza la caja. NotFound, NameRequired, NameTooLong,
    // NameDuplicate, OpeningDateRequired.
    Task<CashAccountItem> UpdateAsync(
        int id, CashAccountCommand command, CancellationToken ct = default);

    // Activa o desactiva. Devuelve false si la caja no existe.
    Task<bool> ToggleActiveAsync(int id, CancellationToken ct = default);
}
