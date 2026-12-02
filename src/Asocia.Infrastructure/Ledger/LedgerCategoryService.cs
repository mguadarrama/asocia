using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// Categorias propias de la asociacion: lecturas para la pagina y el alta,
// la edicion y el activar/desactivar. Nunca se borran.
public sealed class LedgerCategoryService(AsociaDbContext db) : ILedgerCategoryService
{
    public const int MaxNameLength = 100;

    public async Task<IReadOnlyList<LedgerCategoryItem>> ListAsync(
        CancellationToken ct = default) =>
        await db.LedgerCategories
            .AsNoTracking()
            .OrderBy(c => c.Kind)
            .ThenBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .Select(c => new LedgerCategoryItem(
                c.Id, c.Name, c.Kind, c.SortOrder, c.IsActive))
            .ToListAsync(ct);

    public async Task<LedgerCategoryItem?> GetAsync(
        int id, CancellationToken ct = default)
    {
        var category = await db.LedgerCategories
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, ct);
        return category is null ? null : LedgerCategoryItem.From(category);
    }

    public async Task<int> GetNextSortOrderAsync(
        LedgerCategoryKind kind, CancellationToken ct = default)
    {
        var max = await db.LedgerCategories
            .Where(c => c.Kind == kind)
            .Select(c => (int?)c.SortOrder)
            .MaxAsync(ct);
        return (max ?? 0) + 10;
    }

    public async Task<LedgerCategoryItem> CreateAsync(
        LedgerCategoryCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var name = CleanName(command.Name);
        if (await db.LedgerCategories.AnyAsync(c => c.Name == name, ct))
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
        db.LedgerCategories.Add(category);
        await SaveAsync(name, ct);
        return LedgerCategoryItem.From(category);
    }

    public async Task<LedgerCategoryItem> UpdateAsync(
        int id, LedgerCategoryUpdateCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var category = await db.LedgerCategories
            .FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new LedgerCategoryException(
                LedgerCategoryErrorCode.NotFound,
                $"No existe la categoria {id}.");

        var name = CleanName(command.Name);
        if (await db.LedgerCategories.AnyAsync(c => c.Id != id && c.Name == name, ct))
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

    public async Task<bool> ToggleActiveAsync(
        int id, CancellationToken ct = default)
    {
        var category = await db.LedgerCategories
            .FirstOrDefaultAsync(c => c.Id == id, ct);
        if (category is null)
        {
            return false;
        }

        category.IsActive = !category.IsActive;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static string CleanName(string? name)
    {
        var clean = name?.Trim() ?? "";
        if (clean.Length == 0)
        {
            throw new LedgerCategoryException(
                LedgerCategoryErrorCode.NameRequired,
                "El nombre de la categoria es obligatorio.");
        }

        if (clean.Length > MaxNameLength)
        {
            throw new LedgerCategoryException(
                LedgerCategoryErrorCode.NameTooLong,
                $"El nombre no puede tener mas de {MaxNameLength} caracteres.");
        }

        return clean;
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
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw Duplicate(name);
        }
    }
}
