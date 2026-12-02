namespace Asocia.Core.Banking;

// Cada forma en que una operación sobre una cuenta bancaria puede fallar. La
// página traduce cada código a BankingText: los mensajes de las excepciones
// están en castellano en el código y nunca se enseñan al usuario.
public enum BankAccountErrorCode
{
    AccountNotFound,
    NameRequired,
    NameTooLong,
}

// Error de validación de una cuenta bancaria.
public sealed class BankAccountException(BankAccountErrorCode code, string message) : Exception(message)
{
    public BankAccountErrorCode Code { get; } = code;
}

// Cuenta tal como sale en las listas: el IBAN va enmascarado y nunca se
// devuelve el completo. El IBAN entero solo lo enseña BankAccountDetails.
public sealed record BankAccountSummary(int Id, string DisplayName, string MaskedIban);

// Ficha de una cuenta: aquí sí va el IBAN completo.
public sealed record BankAccountDetails(
    int Id,
    string DisplayName,
    string Iban,
    string ParserKey,
    DateTime CreatedAtUtc);

// Cambio de nombre de una cuenta. DisplayName llega tal cual del formulario y
// el servicio lo valida (no vacío y como mucho 100 caracteres).
public sealed record BankAccountRenameCommand(int AccountId, string? DisplayName);

// Lecturas y acciones de las cuentas bancarias. La API usará lo mismo que las
// páginas Razor.
public interface IBankAccountService
{
    // Todas las cuentas, ordenadas por nombre, con el IBAN enmascarado.
    Task<IReadOnlyList<BankAccountSummary>> ListAsync(CancellationToken ct = default);

    // Ficha completa de una cuenta. Null si no existe.
    Task<BankAccountDetails?> GetAsync(int accountId, CancellationToken ct = default);

    // Cambia el nombre visible de la cuenta. Lanza BankAccountException con
    // AccountNotFound, NameRequired o NameTooLong.
    Task RenameAsync(BankAccountRenameCommand command, CancellationToken ct = default);
}
