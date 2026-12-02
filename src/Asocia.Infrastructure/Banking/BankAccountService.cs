using Asocia.Core.Banking;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Banking;

// Cuentas bancarias: listas con el IBAN enmascarado, ficha completa y cambio
// de nombre. Las páginas dejan de tocar AsociaDbContext; la API usará lo
// mismo.
public sealed class BankAccountService(AsociaDbContext db) : IBankAccountService
{
    public async Task<IReadOnlyList<BankAccountSummary>> ListAsync(CancellationToken ct = default)
    {
        var accounts = await db.BankAccounts
            .AsNoTracking()
            .OrderBy(a => a.DisplayName)
            .Select(a => new { a.Id, a.DisplayName, a.Iban })
            .ToListAsync(ct);

        return accounts
            .Select(a => new BankAccountSummary(a.Id, a.DisplayName, BankAccountDisplay.MaskIban(a.Iban)))
            .ToList();
    }

    public async Task<BankAccountDetails?> GetAsync(int accountId, CancellationToken ct = default) =>
        await db.BankAccounts
            .AsNoTracking()
            .Where(a => a.Id == accountId)
            .Select(a => new BankAccountDetails(
                a.Id, a.DisplayName, a.Iban, a.ParserKey, a.CreatedAtUtc))
            .FirstOrDefaultAsync(ct);

    public async Task RenameAsync(BankAccountRenameCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var account = await db.BankAccounts.FindAsync([command.AccountId], ct)
            ?? throw new BankAccountException(
                BankAccountErrorCode.AccountNotFound, $"No existe la cuenta {command.AccountId}.");

        var name = command.DisplayName?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            throw new BankAccountException(
                BankAccountErrorCode.NameRequired, "El nombre de la cuenta no puede estar vacío.");
        }

        if (name.Length > 100)
        {
            throw new BankAccountException(
                BankAccountErrorCode.NameTooLong, "El nombre de la cuenta no puede pasar de 100 caracteres.");
        }

        account.DisplayName = name;
        await db.SaveChangesAsync(ct);
    }
}
