using System.Globalization;
using Asocia.Core.Fees;

namespace Asocia.Tests.Fees.Rules;

// Reglas puras de cuotas, sin base de datos ni servidor de pruebas.
public sealed class FeeRulesTests
{
    // --- Importe ---

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    public void EnsureAmount_ZeroOrNegative_ThrowsArgumentException(string value)
    {
        var amount = decimal.Parse(value, CultureInfo.InvariantCulture);
        var ex = Assert.Throws<ArgumentException>(() => FeeRules.EnsureAmount(amount));
        Assert.Equal("amount", ex.ParamName);
    }

    [Fact]
    public void EnsureAmount_MoreThanTwoDecimals_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => FeeRules.EnsureAmount(10.005m));
        Assert.Equal("amount", ex.ParamName);
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData("150")]
    [InlineData("12.50")]
    public void EnsureAmount_Valid_DoesNotThrow(string value)
    {
        FeeRules.EnsureAmount(decimal.Parse(value, CultureInfo.InvariantCulture));
    }

    // --- Concepto ---

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CleanConcept_Empty_ThrowsConceptRequired(string? concept)
    {
        var ex = Assert.Throws<FeeValidationException>(() => FeeRules.CleanConcept(concept));
        AssertSingle(ex, nameof(FeeChargeCreateCommand.Concept), FeeRuleCode.ConceptRequired);
    }

    [Fact]
    public void CleanConcept_TooLong_ThrowsConceptTooLong()
    {
        var ex = Assert.Throws<FeeValidationException>(() => FeeRules.CleanConcept(new string('a', 201)));
        AssertSingle(ex, nameof(FeeChargeCreateCommand.Concept), FeeRuleCode.ConceptTooLong);
    }

    [Fact]
    public void CleanConcept_Valid_ReturnsTrimmed()
    {
        Assert.Equal("Cuota 2027", FeeRules.CleanConcept("  Cuota 2027  "));
        Assert.Equal(200, FeeRules.CleanConcept(new string('a', 200)).Length);
    }

    // --- Motivo de anulación de una deuda ---

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void CleanCancelReason_Empty_ThrowsReasonRequired(string? reason)
    {
        var ex = Assert.Throws<FeeValidationException>(() => FeeRules.CleanCancelReason(reason));
        AssertSingle(ex, nameof(FeeChargeCancelCommand.Reason), FeeRuleCode.ReasonRequired);
    }

    [Fact]
    public void CleanCancelReason_TooLong_ThrowsReasonTooLong()
    {
        var ex = Assert.Throws<FeeValidationException>(() => FeeRules.CleanCancelReason(new string('x', 501)));
        AssertSingle(ex, nameof(FeeChargeCancelCommand.Reason), FeeRuleCode.ReasonTooLong);
    }

    [Fact]
    public void CleanCancelReason_Valid_ReturnsTrimmed()
    {
        Assert.Equal("Duplicada", FeeRules.CleanCancelReason(" Duplicada "));
        Assert.Equal(500, FeeRules.CleanCancelReason(new string('x', 500)).Length);
    }

    // --- Motivo de anulación de un recibo ---

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void CleanReceiptCancelReason_Empty_ThrowsReceiptReasonRequired(string? reason)
    {
        var ex = Assert.Throws<FeeValidationException>(() => FeeRules.CleanReceiptCancelReason(reason));
        AssertSingle(ex, nameof(ReceiptCancelCommand.Reason), FeeRuleCode.ReceiptReasonRequired);
    }

    [Fact]
    public void CleanReceiptCancelReason_TooLong_ThrowsReceiptReasonTooLong()
    {
        var ex = Assert.Throws<FeeValidationException>(
            () => FeeRules.CleanReceiptCancelReason(new string('x', 501)));
        AssertSingle(ex, nameof(ReceiptCancelCommand.Reason), FeeRuleCode.ReceiptReasonTooLong);
    }

    [Fact]
    public void CleanReceiptCancelReason_Valid_ReturnsTrimmed()
    {
        Assert.Equal("Error", FeeRules.CleanReceiptCancelReason("  Error "));
    }

    // --- Notas de un pago ---

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CleanNotes_Empty_ReturnsNull(string? notes)
    {
        Assert.Null(FeeRules.CleanNotes(notes));
    }

    [Fact]
    public void CleanNotes_TooLong_ThrowsNotesTooLong()
    {
        var ex = Assert.Throws<FeeValidationException>(() => FeeRules.CleanNotes(new string('n', 501)));
        AssertSingle(ex, nameof(FeePaymentCommand.Notes), FeeRuleCode.NotesTooLong);
    }

    [Fact]
    public void CleanNotes_Valid_ReturnsTrimmed()
    {
        Assert.Equal("En mano", FeeRules.CleanNotes(" En mano "));
        Assert.Equal(500, FeeRules.CleanNotes(new string('n', 500))!.Length);
    }

    // --- Mes dentro del periodo de alta ---

    [Fact]
    public void EnsureInsideMembership_BeforeJoinMonth_Throws()
    {
        var ex = Assert.Throws<FeeChargeOutsideMembershipException>(
            () => FeeRules.EnsureInsideMembership(7, new DateOnly(2027, 3, 15), null, new DateOnly(2027, 2, 1)));
        Assert.Equal(7, ex.MemberId);
        Assert.Equal(new DateOnly(2027, 2, 1), ex.Month);
    }

    [Fact]
    public void EnsureInsideMembership_AfterLeaveMonth_Throws()
    {
        var ex = Assert.Throws<FeeChargeOutsideMembershipException>(
            () => FeeRules.EnsureInsideMembership(
                7, new DateOnly(2027, 1, 10), new DateOnly(2027, 5, 20), new DateOnly(2027, 6, 1)));
        Assert.Equal(new DateOnly(2027, 6, 1), ex.Month);
    }

    [Theory]
    [InlineData(2027, 3)] // mes del alta, aunque sea a mitad de mes
    [InlineData(2027, 4)]
    [InlineData(2027, 5)] // mes de la baja: sí cuenta
    public void EnsureInsideMembership_InsidePeriod_DoesNotThrow(int year, int month)
    {
        FeeRules.EnsureInsideMembership(
            7, new DateOnly(2027, 3, 15), new DateOnly(2027, 5, 20), new DateOnly(year, month, 1));
    }

    [Fact]
    public void EnsureInsideMembership_NoLeave_FutureMonth_DoesNotThrow()
    {
        FeeRules.EnsureInsideMembership(7, new DateOnly(2027, 3, 15), null, new DateOnly(2030, 1, 1));
    }

    // --- Anular una deuda ---

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EnsureCanCancel_AlreadyCancelled_ThrowsInvalidOperation(bool hasPayments)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => FeeRules.EnsureCanCancel(42, isCancelled: true, hasPayments));
        Assert.IsNotType<FeeValidationException>(ex);
    }

    [Fact]
    public void EnsureCanCancel_WithPayments_ThrowsChargeHasPayments()
    {
        var ex = Assert.Throws<FeeValidationException>(
            () => FeeRules.EnsureCanCancel(42, isCancelled: false, hasPayments: true));
        AssertSingle(ex, nameof(FeeChargeCancelCommand.ChargeId), FeeRuleCode.ChargeHasPayments);
    }

    [Fact]
    public void EnsureCanCancel_NotCancelledWithoutPayments_DoesNotThrow()
    {
        FeeRules.EnsureCanCancel(42, isCancelled: false, hasPayments: false);
    }

    // --- Tipo de cuota ---

    [Fact]
    public void NormalizeFeeType_Monthly_KeepsDueDayAndTrims()
    {
        var values = FeeRules.NormalizeFeeType(new FeeTypeCommand(
            "  Mensual  ", FeeKind.Periodic, FeePeriod.Monthly, 12.5m, "  Cuota  ", 3, 7));

        Assert.Equal("Mensual", values.Name);
        Assert.Equal("Cuota", values.Description);
        Assert.Equal(3, values.DueDay);
        Assert.Equal(7, values.EarlyPaymentDays);
    }

    [Fact]
    public void NormalizeFeeType_NotMonthly_UsesDefaultsAndNullDescription()
    {
        var values = FeeRules.NormalizeFeeType(new FeeTypeCommand(
            "Ingreso", FeeKind.Entry, FeePeriod.None, 50m, "   ", 99, -3));

        Assert.Null(values.Description);
        Assert.Equal(10, values.DueDay);
        Assert.Equal(5, values.EarlyPaymentDays);
    }

    [Fact]
    public void NormalizeFeeType_AllInvalid_ReportsEveryViolation()
    {
        var ex = Assert.Throws<FeeValidationException>(() => FeeRules.NormalizeFeeType(new FeeTypeCommand(
            " ", FeeKind.Periodic, FeePeriod.None, 0m, new string('d', 1001), 0, 0)));

        Assert.Equal(
            [FeeRuleCode.TypeNameRequired, FeeRuleCode.TypePeriodRequired,
             FeeRuleCode.TypeAmountPositive, FeeRuleCode.TypeDescriptionTooLong],
            ex.Violations.Select(v => v.Code));
    }

    [Fact]
    public void NormalizeFeeType_MonthlyOutOfRange_ReportsDueDayAndEarlyDays()
    {
        var ex = Assert.Throws<FeeValidationException>(() => FeeRules.NormalizeFeeType(new FeeTypeCommand(
            new string('n', 201), FeeKind.Periodic, FeePeriod.Monthly, 1.001m, null, 29, 16)));

        Assert.Equal(
            [FeeRuleCode.TypeNameTooLong, FeeRuleCode.TypeAmountTooManyDecimals,
             FeeRuleCode.TypeDueDayRange, FeeRuleCode.TypeEarlyPaymentDaysRange],
            ex.Violations.Select(v => v.Code));
    }

    [Fact]
    public void NormalizeFeeType_NotPeriodicWithPeriod_ReportsPeriodMustBeNone()
    {
        var ex = Assert.Throws<FeeValidationException>(() => FeeRules.NormalizeFeeType(new FeeTypeCommand(
            "Extra", FeeKind.Extraordinary, FeePeriod.Annual, 20m, null, 10, 5)));

        AssertSingle(ex, nameof(FeeTypeCommand.Period), FeeRuleCode.TypePeriodMustBeNone);
    }

    private static void AssertSingle(FeeValidationException ex, string field, FeeRuleCode code)
    {
        var violation = Assert.Single(ex.Violations);
        Assert.Equal(field, violation.Field);
        Assert.Equal(code, violation.Code);
    }
}
