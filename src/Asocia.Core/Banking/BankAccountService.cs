using Asocia.Core.Common;

namespace Asocia.Core.Banking;

// Caso de uso de las cuentas bancarias: el cambio de nombre. Las lecturas
// (listas con el IBAN enmascarado y la ficha completa) se reenvían a
// IBankAccountQueryService.
public sealed class BankAccountService(
    IBankAccountRepository accounts,
    IBankAccountQueryService queries,
    IUnitOfWork unitOfWork) : IBankAccountService
{
    public const int MaxDisplayNameLength = 100;

    public Task<IReadOnlyList<BankAccountSummary>> ListAsync(CancellationToken ct = default) =>
        queries.ListAsync(ct);

    public Task<BankAccountDetails?> GetAsync(int accountId, CancellationToken ct = default) =>
        queries.GetAsync(accountId, ct);

    public async Task RenameAsync(BankAccountRenameCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var account = await accounts.FindAsync(command.AccountId, ct)
            ?? throw new BankAccountException(
                BankAccountErrorCode.AccountNotFound, $"No existe la cuenta {command.AccountId}.");

        var name = command.DisplayName?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            throw new BankAccountException(
                BankAccountErrorCode.NameRequired, "El nombre de la cuenta no puede estar vacío.");
        }

        if (name.Length > MaxDisplayNameLength)
        {
            throw new BankAccountException(
                BankAccountErrorCode.NameTooLong, "El nombre de la cuenta no puede pasar de 100 caracteres.");
        }

        account.DisplayName = name;
        await unitOfWork.SaveChangesAsync(ct);
    }
}
