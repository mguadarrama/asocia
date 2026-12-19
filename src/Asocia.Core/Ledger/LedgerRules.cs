using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Members;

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

    // Roles de los socios que pueden mandar justificantes al buzón.
    public static readonly IReadOnlyList<AppRole> InboxSenderRoles = [AppRole.Treasurer, AppRole.Admin];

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

    // Categoria sugerida para un movimiento del banco con las reglas ya
    // cargadas (con su Category), o null. Una regla de Moviment + Mes dades
    // gana a una que solo mira Moviment; la categoria tiene que estar activa
    // y ser del tipo del importe (o de traspaso). Si hubiera dos reglas
    // equivalentes, manda la primera aprendida (orden por Id).
    public static LedgerCategory? SuggestCategory(
        BankTransaction transaction, IReadOnlyList<CategoryRule> rules)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(rules);

        var kind = KindOfAmount(transaction.Amount);
        if (kind is null)
        {
            return null;
        }

        var movementKey = CategoryRuleKeys.Movement(transaction);
        var detailsKey = CategoryRuleKeys.Details(transaction);
        var ordered = rules.OrderBy(r => r.Id);

        // Primero la regla mas concreta: Moviment y Mes dades.
        if (detailsKey is not null)
        {
            var both = ordered.FirstOrDefault(r =>
                r.DetailsKey is not null
                && string.Equals(r.MovementKey, movementKey, StringComparison.Ordinal)
                && string.Equals(r.DetailsKey, detailsKey, StringComparison.Ordinal)
                && RuleApplies(r, kind.Value));
            if (both is not null)
            {
                return both.Category;
            }
        }

        // Si no, la que solo mira Moviment (DetailsKey null).
        var movementOnly = ordered.FirstOrDefault(r =>
            r.DetailsKey is null
            && string.Equals(r.MovementKey, movementKey, StringComparison.Ordinal)
            && RuleApplies(r, kind.Value));
        return movementOnly?.Category;
    }

    // Movimientos que se pueden clasificar. Gastos: pendientes de revisar o
    // ya clasificados (para cambiar la categoria). Ingresos: marcados como
    // «No es cuota» o ya clasificados. Los ingresos sin revisar siguen en
    // Revisar ingresos; los Matched y los Ignored no se clasifican.
    public static bool IsClassifiable(BankTransaction transaction)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        return transaction.Amount != 0
            && (transaction.Amount < 0
                ? transaction.Status is BankTransactionStatus.Unreviewed or BankTransactionStatus.Categorized
                : transaction.Status is BankTransactionStatus.NotAFee or BankTransactionStatus.Categorized);
    }

    // Una regla de gastos no puede apuntar a una categoria de ingresos (ni
    // al reves): la categoria nueva tiene que ser del tipo aprendido o de
    // traspaso. Una regla de traspaso (o sin categoria) puede pasar a
    // cualquiera.
    public static bool CanRuleMoveTo(LedgerCategoryKind? ruleKind, LedgerCategoryKind newKind) =>
        ruleKind is null
        || ruleKind == LedgerCategoryKind.Transfer
        || newKind == ruleKind
        || newKind == LedgerCategoryKind.Transfer;

    private static bool RuleApplies(CategoryRule rule, LedgerCategoryKind kind) =>
        rule.Category is { IsActive: true } category && Accepts(category.Kind, kind);

    // Concepto de un movimiento del banco para las pantallas y la
    // exportacion: junta las dos columnas del extracto.
    public static string BankConcept(string movement, string details)
    {
        var first = movement.Trim();
        var second = details.Trim();
        if (first.Length == 0)
        {
            return second;
        }

        return second.Length == 0 ? first : $"{first} - {second}";
    }

    // El nombre original de un justificante solo se guarda en la base de
    // datos: nunca se usa como ruta. Se quita cualquier directorio que llegue
    // del navegador y se recorta a 255 caracteres.
    public static string SafeOriginalFileName(string? fileName)
    {
        var name = Path.GetFileName((fileName ?? "").Trim());
        if (name.Length == 0)
        {
            return "documento";
        }

        return name.Length <= 255 ? name : name[..255];
    }

    // Dirección de un remitente del buzón: misma normalización que
    // Member.Email, y admite "Nombre <email>". Vacía si no hay dirección.
    public static string NormalizeInboxAddress(string? address)
    {
        var text = (address ?? "").Trim();
        var start = text.LastIndexOf('<');
        var end = text.LastIndexOf('>');
        if (start >= 0 && end > start)
        {
            text = text[(start + 1)..end];
        }

        return MemberCsvParser.NormalizeEmail(text) ?? "";
    }

    // Remitentes autorizados del buzón, con el socio de cada uno (null para
    // los de la lista de configuración). Si una dirección es de un socio y
    // también está en la lista, cuenta como del socio. El correo se puede
    // falsificar: es un límite conocido, documentado en el despliegue.
    public static Dictionary<string, int?> AuthorizedInboxSenders(
        IEnumerable<InboxSenderMember> members, string? allowedSenders)
    {
        ArgumentNullException.ThrowIfNull(members);
        var authorized = new Dictionary<string, int?>(StringComparer.Ordinal);

        foreach (var member in members)
        {
            var email = NormalizeInboxAddress(member.Email);
            if (email.Length > 0)
            {
                authorized.TryAdd(email, member.MemberId);
            }
        }

        foreach (var extra in (allowedSenders ?? "").Split(','))
        {
            var email = NormalizeInboxAddress(extra);
            if (email.Length > 0)
            {
                authorized.TryAdd(email, null);
            }
        }

        return authorized;
    }

    // Errores de un adjunto que no lo hacen un justificante válido: se ignora
    // ese adjunto y se sigue con el resto del mensaje.
    public static bool IsIgnorableInboxAttachment(SupportingDocumentErrorCode code) =>
        code is SupportingDocumentErrorCode.EmptyFile
            or SupportingDocumentErrorCode.TooLarge
            or SupportingDocumentErrorCode.UnsupportedType;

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
