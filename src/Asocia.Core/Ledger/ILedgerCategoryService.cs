namespace Asocia.Core.Ledger;

// Datos de alta de una categoria. El tipo no se puede cambiar despues de
// crearla (cambiarlo dejaria reglas y movimientos con el tipo equivocado).
public sealed record LedgerCategoryCommand(
    string Name,
    LedgerCategoryKind Kind,
    int SortOrder,
    bool IsActive);

// Datos de edicion: el tipo se conserva.
public sealed record LedgerCategoryUpdateCommand(
    string Name,
    int SortOrder,
    bool IsActive);

// Categorias propias de la asociacion. No se borran: una categoria en uso
// romperia el historial, asi que solo se activan o desactivan (y se
// reordenan con SortOrder). Los errores de negocio lanzan
// LedgerCategoryException con su codigo.
public interface ILedgerCategoryService
{
    // Todas las categorias, por tipo, orden y nombre.
    Task<IReadOnlyList<LedgerCategoryItem>> ListAsync(CancellationToken ct = default);

    // Una categoria para el formulario de edicion. Null si no existe.
    Task<LedgerCategoryItem?> GetAsync(int id, CancellationToken ct = default);

    // Siguiente hueco de orden para el tipo (el maximo mas 10).
    Task<int> GetNextSortOrderAsync(
        LedgerCategoryKind kind, CancellationToken ct = default);

    // Crea la categoria. NameRequired, NameTooLong, NameDuplicate.
    Task<LedgerCategoryItem> CreateAsync(
        LedgerCategoryCommand command, CancellationToken ct = default);

    // Actualiza nombre, orden y estado; el tipo no cambia. NotFound,
    // NameRequired, NameTooLong, NameDuplicate.
    Task<LedgerCategoryItem> UpdateAsync(
        int id, LedgerCategoryUpdateCommand command, CancellationToken ct = default);

    // Activa o desactiva. Devuelve false si la categoria no existe.
    Task<bool> ToggleActiveAsync(int id, CancellationToken ct = default);
}
