using Asocia.Core.Common;

namespace Asocia.Core.Ledger;

// Caso de uso de las cajas de efectivo: alta, edicion y activar/desactivar.
// No se borran: se desactivan para no romper el historial de apuntes. Las
// lecturas se reenvían a ICashAccountQueryService.
public sealed class CashAccountService(
    ICashAccountRepository accounts,
    ICashAccountQueryService queries,
    IUnitOfWork unitOfWork) : ICashAccountService
{
    public const int MaxNameLength = LedgerRules.CashAccountNameMaxLength;

    public Task<IReadOnlyList<CashAccountRow>> ListAsync(CancellationToken ct = default) =>
        queries.ListAsync(ct);

    public Task<CashAccountItem?> GetAsync(int id, CancellationToken ct = default) =>
        queries.GetAsync(id, ct);

    public async Task<CashAccountItem> CreateAsync(
        CashAccountCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var name = LedgerRules.CleanCashAccountName(command.Name);
        LedgerRules.ValidateOpeningBalance(command.OpeningBalance);
        LedgerRules.ValidateOpeningDate(command.OpeningDate);

        if (await accounts.NameExistsAsync(name, ct: ct))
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
        accounts.Add(account);
        await SaveAsync(name, ct);
        return CashAccountItem.From(account);
    }

    public async Task<CashAccountItem> UpdateAsync(
        int id, CashAccountCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var account = await accounts.FindAsync(id, ct)
            ?? throw new CashAccountException(
                CashAccountErrorCode.NotFound,
                $"No existe la caja {id}.");

        var name = LedgerRules.CleanCashAccountName(command.Name);
        LedgerRules.ValidateOpeningBalance(command.OpeningBalance);
        LedgerRules.ValidateOpeningDate(command.OpeningDate);

        if (await accounts.NameExistsAsync(name, id, ct))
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

    public async Task<bool> ToggleActiveAsync(int id, CancellationToken ct = default)
    {
        var account = await accounts.FindAsync(id, ct);
        if (account is null)
        {
            return false;
        }

        account.IsActive = !account.IsActive;
        await unitOfWork.SaveChangesAsync(ct);
        return true;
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
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (UniqueConstraintException)
        {
            throw Duplicate(name);
        }
    }
}
