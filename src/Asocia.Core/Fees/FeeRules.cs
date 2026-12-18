namespace Asocia.Core.Fees;

// Reglas puras del módulo de cuotas: no necesitan base de datos, así que se
// prueban sin SQLite. Los servicios de Infrastructure las llaman antes de
// leer o escribir. Lanzan los mismos códigos y excepciones que la página
// traduce; el contrato es el código, nunca el mensaje.
public static class FeeRules
{
    public const int TypeNameMaxLength = 200;
    public const int TypeDescriptionMaxLength = 1000;
    public const int ConceptMaxLength = 200;
    public const int ReasonMaxLength = 500;
    public const int NotesMaxLength = 500;

    // Valores que se guardan en los tipos no mensuales, donde no se usan.
    public const int DefaultDueDay = 10;
    public const int DefaultEarlyPaymentDays = 5;

    // Normaliza y valida el comando de un tipo de cuota. Devuelve los valores
    // que se guardan (nombre y descripción ya recortados, y 10/5 en los tipos
    // no mensuales). Si algo no cumple, lanza FeeValidationException con
    // todas las reglas incumplidas.
    public static NormalizedFeeType NormalizeFeeType(FeeTypeCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        var violations = new List<FeeRuleViolation>();
        var name = command.Name?.Trim() ?? "";
        if (name.Length == 0)
        {
            violations.Add(new(nameof(FeeTypeCommand.Name), FeeRuleCode.TypeNameRequired));
        }
        else if (name.Length > TypeNameMaxLength)
        {
            violations.Add(new(nameof(FeeTypeCommand.Name), FeeRuleCode.TypeNameTooLong));
        }

        if (command.Kind == FeeKind.Periodic && command.Period == FeePeriod.None)
        {
            violations.Add(new(nameof(FeeTypeCommand.Period), FeeRuleCode.TypePeriodRequired));
        }
        else if (command.Kind != FeeKind.Periodic && command.Period != FeePeriod.None)
        {
            violations.Add(new(nameof(FeeTypeCommand.Period), FeeRuleCode.TypePeriodMustBeNone));
        }

        if (command.DefaultAmount <= 0)
        {
            violations.Add(new(
                nameof(FeeTypeCommand.DefaultAmount), FeeRuleCode.TypeAmountPositive));
        }
        else if (MoneyRules.HasMoreThanTwoDecimals(command.DefaultAmount))
        {
            violations.Add(new(
                nameof(FeeTypeCommand.DefaultAmount), FeeRuleCode.TypeAmountTooManyDecimals));
        }

        var description = command.Description?.Trim();
        if ((description?.Length ?? 0) > TypeDescriptionMaxLength)
        {
            violations.Add(new(
                nameof(FeeTypeCommand.Description), FeeRuleCode.TypeDescriptionTooLong));
        }

        var monthly = command.Kind == FeeKind.Periodic && command.Period == FeePeriod.Monthly;
        if (monthly)
        {
            if (command.DueDay is < 1 or > 28)
            {
                violations.Add(new(nameof(FeeTypeCommand.DueDay), FeeRuleCode.TypeDueDayRange));
            }

            if (command.EarlyPaymentDays is < 0 or > 15)
            {
                violations.Add(new(
                    nameof(FeeTypeCommand.EarlyPaymentDays), FeeRuleCode.TypeEarlyPaymentDaysRange));
            }
        }

        if (violations.Count > 0)
        {
            throw new FeeValidationException(violations);
        }

        return new NormalizedFeeType(
            name,
            command.Kind,
            command.Period,
            command.DefaultAmount,
            string.IsNullOrEmpty(description) ? null : description,
            monthly ? command.DueDay : DefaultDueDay,
            monthly ? command.EarlyPaymentDays : DefaultEarlyPaymentDays);
    }

    // Importe positivo y con dos decimales como mucho. Sigue siendo
    // ArgumentException a propósito: es la regla de dinero compartida con la
    // caja y el banco, y hay tests de otros módulos que fijan ese tipo.
    public static void EnsureAmount(decimal amount)
    {
        if (amount <= 0)
        {
            throw new ArgumentException("El importe tiene que ser mayor que cero.", nameof(amount));
        }

        if (MoneyRules.HasMoreThanTwoDecimals(amount))
        {
            throw new ArgumentException("El importe no puede tener más de 2 decimales.", nameof(amount));
        }
    }

    // Concepto de una deuda: obligatorio y de 200 caracteres como mucho.
    public static string CleanConcept(string? concept)
    {
        var clean = concept?.Trim() ?? "";
        if (clean.Length == 0)
        {
            throw new FeeValidationException(
                [new(nameof(FeeChargeCreateCommand.Concept), FeeRuleCode.ConceptRequired)]);
        }

        if (clean.Length > ConceptMaxLength)
        {
            throw new FeeValidationException(
                [new(nameof(FeeChargeCreateCommand.Concept), FeeRuleCode.ConceptTooLong)]);
        }

        return clean;
    }

    // Motivo para anular una deuda: obligatorio y de 500 caracteres como mucho.
    public static string CleanCancelReason(string? reason)
    {
        var clean = reason?.Trim() ?? "";
        if (clean.Length == 0)
        {
            throw new FeeValidationException(
                [new(nameof(FeeChargeCancelCommand.Reason), FeeRuleCode.ReasonRequired)]);
        }

        if (clean.Length > ReasonMaxLength)
        {
            throw new FeeValidationException(
                [new(nameof(FeeChargeCancelCommand.Reason), FeeRuleCode.ReasonTooLong)]);
        }

        return clean;
    }

    // Notas de un pago: opcionales (vacías se guardan como null) y de 500
    // caracteres como mucho.
    public static string? CleanNotes(string? notes)
    {
        var clean = notes?.Trim() ?? "";
        if (clean.Length == 0)
        {
            return null;
        }

        if (clean.Length > NotesMaxLength)
        {
            throw new FeeValidationException(
                [new(nameof(FeePaymentCommand.Notes), FeeRuleCode.NotesTooLong)]);
        }

        return clean;
    }

    // Motivo para anular un recibo: obligatorio y de 500 caracteres como mucho.
    public static string CleanReceiptCancelReason(string? reason)
    {
        var clean = reason?.Trim() ?? "";
        if (clean.Length == 0)
        {
            throw new FeeValidationException(
                [new(nameof(ReceiptCancelCommand.Reason), FeeRuleCode.ReceiptReasonRequired)]);
        }

        if (clean.Length > ReasonMaxLength)
        {
            throw new FeeValidationException(
                [new(nameof(ReceiptCancelCommand.Reason), FeeRuleCode.ReceiptReasonTooLong)]);
        }

        return clean;
    }

    // Un mes fuera del periodo de alta no se puede asegurar: ni antes del
    // alta ni después de la baja. El mes de la baja sí cuenta.
    public static void EnsureInsideMembership(
        int memberId, DateOnly joinedOn, DateOnly? leftOn, DateOnly month)
    {
        var start = RecurringFeeCalendar.FirstOfMonth(joinedOn);
        var end = leftOn.HasValue
            ? RecurringFeeCalendar.FirstOfMonth(leftOn.Value)
            : (DateOnly?)null;
        if (month < start || (end.HasValue && month > end.Value))
        {
            throw new FeeChargeOutsideMembershipException(memberId, month);
        }
    }

    // Si una deuda se puede anular. Una ya anulada no se vuelve a anular. Con
    // dinero encima tampoco: el pago quedaría colgado de una cuota anulada y
    // el movimiento del banco seguiría conciliado. Primero se quita el pago
    // por su vía (a mano, desde la caja o deshaciendo la conciliación).
    public static void EnsureCanCancel(int chargeId, bool isCancelled, bool hasPayments)
    {
        if (isCancelled)
        {
            throw new InvalidOperationException($"La deuda {chargeId} ya está anulada.");
        }

        if (hasPayments)
        {
            throw new FeeValidationException(
                [new(nameof(FeeChargeCancelCommand.ChargeId), FeeRuleCode.ChargeHasPayments)]);
        }
    }
}

// Valores de un tipo de cuota ya normalizados y validados, listos para
// guardar.
public sealed record NormalizedFeeType(
    string Name,
    FeeKind Kind,
    FeePeriod Period,
    decimal DefaultAmount,
    string? Description,
    int DueDay,
    int EarlyPaymentDays);
