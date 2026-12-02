using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// Cajas de efectivo: listado con saldo, alta, edicion y activar/desactivar.
// No se borran: se desactivan para no romper el historial de apuntes.
public sealed class CashAccountService(AsociaDbContext db) : ICashAccountService
{
    public const int MaxNameLength = 100;

    public async Task<IReadOnlyList<CashAccountRow>> ListAsync(
        CancellationToken ct = default)
    {
        var accounts = await db.CashAccounts
            .AsNoTracking()
            .OrderBy(a => a.Name)
            .ToListAsync(ct);

        // Una sola consulta para el saldo de todas las cajas.
        var sums = await db.CashEntries
            .AsNoTracking()
            .GroupBy(e => e.CashAccountId)
            .Select(g => new { CashAccountId = g.Key, Sum = g.Sum(e => e.Amount) })
            .ToDictionaryAsync(r => r.CashAccountId, r => r.Sum, ct);

        return accounts
            .Select(a => new CashAccountRow(
                CashAccountItem.From(a),
                a.OpeningBalance + sums.GetValueOrDefault(a.Id)))
            .ToList();
    }

    public async Task<CashAccountItem?> GetAsync(
        int id, CancellationToken ct = default)
    {
        var account = await db.CashAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id, ct);
        return account is null ? null : CashAccountItem.From(account);
    }

    public async Task<CashAccountItem> CreateAsync(
        CashAccountCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var name = CleanName(command.Name);
        ValidateOpeningBalance(command.OpeningBalance);
        ValidateOpeningDate(command.OpeningDate);

        if (await db.CashAccounts.AnyAsync(a => a.Name == name, ct))
        {
            throw Duplicate(name);
        }

        var account = new CashAccount
        {
            Name = name,
            OpeningBalance = command.OpeningBalance,
            OpeningDate = command.OpeningDate,
            IsActive = command.IsActive,
        };
        db.CashAccounts.Add(account);
        await SaveAsync(name, ct);
        return CashAccountItem.From(account);
    }

    public async Task<CashAccountItem> UpdateAsync(
        int id, CashAccountCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var account = await db.CashAccounts
            .FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new CashAccountException(
                CashAccountErrorCode.NotFound,
                $"No existe la caja {id}.");

        var name = CleanName(command.Name);
        ValidateOpeningBalance(command.OpeningBalance);
        ValidateOpeningDate(command.OpeningDate);

        if (await db.CashAccounts.AnyAsync(a => a.Id != id && a.Name == name, ct))
        {
            throw Duplicate(name);
        }

        account.Name = name;
        account.OpeningBalance = command.OpeningBalance;
        account.OpeningDate = command.OpeningDate;
        account.IsActive = command.IsActive;
        await SaveAsync(name, ct);
        return CashAccountItem.From(account);
    }

    public async Task<bool> ToggleActiveAsync(
        int id, CancellationToken ct = default)
    {
        var account = await db.CashAccounts
            .FirstOrDefaultAsync(a => a.Id == id, ct);
        if (account is null)
        {
            return false;
        }

        account.IsActive = !account.IsActive;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static string CleanName(string? name)
    {
        var clean = name?.Trim() ?? "";
        if (clean.Length == 0)
        {
            throw new CashAccountException(
                CashAccountErrorCode.NameRequired,
                "El nombre de la caja es obligatorio.");
        }

        if (clean.Length > MaxNameLength)
        {
            throw new CashAccountException(
                CashAccountErrorCode.NameTooLong,
                $"El nombre no puede tener mas de {MaxNameLength} caracteres.");
        }

        return clean;
    }

    // Los importes con mas de dos decimales son ArgumentException: regla de
    // dinero compartida con cuotas y banco.
    private static void ValidateOpeningBalance(decimal balance)
    {
        if (MoneyRules.HasMoreThanTwoDecimals(balance))
        {
            throw new ArgumentException(
                "El saldo inicial no puede tener más de 2 decimales.",
                nameof(balance));
        }
    }

    private static void ValidateOpeningDate(DateOnly date)
    {
        if (date == default)
        {
            throw new CashAccountException(
                CashAccountErrorCode.OpeningDateRequired,
                "La fecha del saldo inicial es obligatoria.");
        }
    }

    private static CashAccountException Duplicate(string name) =>
        new(
            CashAccountErrorCode.NameDuplicate,
            $"Ya existe una caja con el nombre «{name}».");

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
