using Asocia.Core.Fees;

namespace Asocia.Core.Ledger;

// Reglas puras de la caja (sin base de datos): limpian y validan lo que
// llega antes de que el servicio lo guarde. La unicidad de los nombres y
// todo lo que necesita consultar datos lo comprueba el servicio.
public static class LedgerRules
{
    public const int CashAccountNameMaxLength = 100;

    public const int CategoryNameMaxLength = 100;

    public const int CashEntryDescriptionMaxLength = 300;

    // Mas de dos anos no se exporta de golpe.
    public const int ExportMaxYears = 2;

    public const int SenderEmailMaxLength = 320;

    public const int DocumentNotesMaxLength = 1000;

    public static string CleanCashAccountName(string? name)
    {
        var clean = name?.Trim() ?? "";
        if (clean.Length == 0)
        {
            throw new CashAccountException(
                CashAccountErrorCode.NameRequired,
                "El nombre de la caja es obligatorio.");
        }

        if (clean.Length > CashAccountNameMaxLength)
        {
            throw new CashAccountException(
                CashAccountErrorCode.NameTooLong,
                $"El nombre no puede tener mas de {CashAccountNameMaxLength} caracteres.");
        }

        return clean;
    }

    // Los importes con mas de dos decimales son ArgumentException: regla de
    // dinero compartida con cuotas y banco.
    public static void ValidateOpeningBalance(decimal balance)
    {
        if (MoneyRules.HasMoreThanTwoDecimals(balance))
        {
            throw new ArgumentException(
                "El saldo inicial no puede tener más de 2 decimales.",
                nameof(balance));
        }
    }

    public static void ValidateOpeningDate(DateOnly date)
    {
        if (date == default)
        {
            throw new CashAccountException(
                CashAccountErrorCode.OpeningDateRequired,
                "La fecha del saldo inicial es obligatoria.");
        }
    }

    public static string CleanCategoryName(string? name)
    {
        var clean = name?.Trim() ?? "";
        if (clean.Length == 0)
        {
            throw new LedgerCategoryException(
                LedgerCategoryErrorCode.NameRequired,
                "El nombre de la categoria es obligatorio.");
        }

        if (clean.Length > CategoryNameMaxLength)
        {
            throw new LedgerCategoryException(
                LedgerCategoryErrorCode.NameTooLong,
                $"El nombre no puede tener mas de {CategoryNameMaxLength} caracteres.");
        }

        return clean;
    }

    public static string CleanEntryDescription(string? description)
    {
        var clean = description?.Trim() ?? "";
        if (clean.Length == 0)
        {
            throw new ArgumentException("La descripcion es obligatoria.", nameof(description));
        }

        if (clean.Length > CashEntryDescriptionMaxLength)
        {
            throw new ArgumentException(
                $"La descripcion no puede tener mas de {CashEntryDescriptionMaxLength} caracteres.",
                nameof(description));
        }

        return clean;
    }

    public static void ValidateEntryAmount(decimal amount)
    {
        if (amount == 0)
        {
            throw new ArgumentException("El importe no puede ser cero.", nameof(amount));
        }

        if (MoneyRules.HasMoreThanTwoDecimals(amount))
        {
            throw new ArgumentException("El importe no puede tener más de 2 decimales.", nameof(amount));
        }
    }

    // Tipo de categoria que corresponde al signo de un importe: gasto si es
    // negativo, ingreso si es positivo y ninguno si es 0.
    public static LedgerCategoryKind? KindOfAmount(decimal amount) =>
        amount < 0 ? LedgerCategoryKind.Expense
        : amount > 0 ? LedgerCategoryKind.Income
        : null;

    // Las categorias de traspaso sirven para los dos signos (ingresar
    // efectivo en el banco o sacarlo); el resto solo para el suyo.
    public static bool Accepts(LedgerCategoryKind categoryKind, LedgerCategoryKind kind) =>
        categoryKind == kind || categoryKind == LedgerCategoryKind.Transfer;

    // Si una categoria vale para un apunte de caja con ese importe. Un
    // importe 0 cuenta como gasto (los apuntes nunca valen 0: lo rechaza
    // ValidateEntryAmount antes).
    public static bool CategoryAccepts(LedgerCategoryKind categoryKind, decimal amount) =>
        Accepts(categoryKind, amount > 0 ? LedgerCategoryKind.Income : LedgerCategoryKind.Expense);

    public static void ValidateExportRange(DateOnly from, DateOnly to)
    {
        if (to < from)
        {
            throw new LedgerExportException(
                LedgerExportErrorCode.InvalidRange,
                "The end date cannot be earlier than the start date.");
        }

        if (to > from.AddYears(ExportMaxYears).AddDays(-1))
        {
            throw new LedgerExportException(
                LedgerExportErrorCode.RangeTooLong,
                $"The range cannot be longer than {ExportMaxYears} years.");
        }
    }

    // Email del remitente de un justificante: en minusculas, recortado al
    // maximo y null si llega vacio.
    public static string? CleanSenderEmail(string? senderEmail)
    {
        var clean = (senderEmail ?? "").Trim().ToLowerInvariant();
        if (clean.Length == 0)
        {
            return null;
        }

        return clean.Length <= SenderEmailMaxLength ? clean : clean[..SenderEmailMaxLength];
    }

    public static string? CleanDocumentNotes(string? notes)
    {
        var clean = (notes ?? "").Trim();
        if (clean.Length == 0)
        {
            return null;
        }

        return clean.Length <= DocumentNotesMaxLength ? clean : clean[..DocumentNotesMaxLength];
    }
}
