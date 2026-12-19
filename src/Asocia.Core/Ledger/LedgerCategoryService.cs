using Asocia.Core.Common;

namespace Asocia.Core.Ledger;

// Caso de uso de las categorías propias de la asociación: alta, edición y
// activar/desactivar. Nunca se borran. Las lecturas se reenvían a
// ILedgerCategoryQueryService.
public sealed class LedgerCategoryService(
    ILedgerCategoryRepository categories,
    ILedgerCategoryQueryService queries,
    IUnitOfWork unitOfWork) : ILedgerCategoryService
{
    public const int MaxNameLength = LedgerRules.CategoryNameMaxLength;

    public Task<IReadOnlyList<LedgerCategoryItem>> ListAsync(CancellationToken ct = default) =>
        queries.ListAsync(ct);

    public Task<LedgerCategoryItem?> GetAsync(int id, CancellationToken ct = default) =>
        queries.GetAsync(id, ct);

    public Task<int> GetNextSortOrderAsync(LedgerCategoryKind kind, CancellationToken ct = default) =>
        queries.GetNextSortOrderAsync(kind, ct);

    public async Task<LedgerCategoryItem> CreateAsync(
        LedgerCategoryCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var name = LedgerRules.CleanCategoryName(command.Name);
        if (await categories.NameExistsAsync(name, ct: ct))
        {
            throw Duplicate(name);
        }

        var category = new LedgerCategory
        {
            Name = name,
            Kind = command.Kind,
            SortOrder = command.SortOrder,
            IsActive = command.IsActive,
        };
        categories.Add(category);
        await SaveAsync(name, ct);
        return LedgerCategoryItem.From(category);
    }

    public async Task<LedgerCategoryItem> UpdateAsync(
        int id, LedgerCategoryUpdateCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var category = await categories.FindAsync(id, ct)
            ?? throw new LedgerCategoryException(
                LedgerCategoryErrorCode.NotFound,
                $"No existe la categoria {id}.");

        var name = LedgerRules.CleanCategoryName(command.Name);
        if (await categories.NameExistsAsync(name, id, ct))
        {
            throw Duplicate(name);
        }

        // El tipo no se cambia: las reglas y los movimientos ya clasificados
        // dejarian de cuadrar.
        category.Name = name;
        category.SortOrder = command.SortOrder;
        category.IsActive = command.IsActive;
        await SaveAsync(name, ct);
        return LedgerCategoryItem.From(category);
    }

    public async Task<bool> ToggleActiveAsync(int id, CancellationToken ct = default)
    {
        var category = await categories.FindAsync(id, ct);
        if (category is null)
        {
            return false;
        }

        category.IsActive = !category.IsActive;
        await unitOfWork.SaveChangesAsync(ct);
        return true;
    }

    private static LedgerCategoryException Duplicate(string name) =>
        new(
            LedgerCategoryErrorCode.NameDuplicate,
            $"Ya existe una categoria con el nombre «{name}».");

    // El indice unico manda si dos altas o ediciones coinciden a la vez.
    private async Task SaveAsync(string name, CancellationToken ct)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (UniqueConstraintException)
        {
            throw Duplicate(name);
        }
    }
}
