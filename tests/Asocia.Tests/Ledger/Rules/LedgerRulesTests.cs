using Asocia.Core.Ledger;

namespace Asocia.Tests.Ledger.Rules;

// Reglas puras de la caja: sin base de datos ni servidor.
public sealed class LedgerRulesTests
{
    [Fact]
    public void CashAccountName_IsTrimmed()
    {
        Assert.Equal("Caja", LedgerRules.CleanCashAccountName("  Caja  "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CashAccountName_Empty_IsRequired(string? name)
    {
        var ex = Assert.Throws<CashAccountException>(() => LedgerRules.CleanCashAccountName(name));
        Assert.Equal(CashAccountErrorCode.NameRequired, ex.Code);
    }

    [Fact]
    public void CashAccountName_AtLimit_IsAccepted_AndOverLimit_IsTooLong()
    {
        var atLimit = new string('a', LedgerRules.CashAccountNameMaxLength);
        Assert.Equal(atLimit, LedgerRules.CleanCashAccountName(" " + atLimit + " "));

        var ex = Assert.Throws<CashAccountException>(
            () => LedgerRules.CleanCashAccountName(atLimit + "a"));
        Assert.Equal(CashAccountErrorCode.NameTooLong, ex.Code);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-12.5")]
    [InlineData("100.25")]
    public void OpeningBalance_WithTwoDecimalsOrLess_IsAccepted(string balance)
    {
        LedgerRules.ValidateOpeningBalance(decimal.Parse(balance, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void OpeningBalance_WithThreeDecimals_IsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => LedgerRules.ValidateOpeningBalance(10.001m));
        Assert.Equal("balance", ex.ParamName);
    }

    [Fact]
    public void OpeningDate_Default_IsRequired()
    {
        var ex = Assert.Throws<CashAccountException>(() => LedgerRules.ValidateOpeningDate(default));
        Assert.Equal(CashAccountErrorCode.OpeningDateRequired, ex.Code);

        LedgerRules.ValidateOpeningDate(new DateOnly(2026, 1, 1));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void CategoryName_Empty_IsRequired(string? name)
    {
        var ex = Assert.Throws<LedgerCategoryException>(() => LedgerRules.CleanCategoryName(name));
        Assert.Equal(LedgerCategoryErrorCode.NameRequired, ex.Code);
    }

    [Fact]
    public void CategoryName_IsTrimmed_AndOverLimit_IsTooLong()
    {
        Assert.Equal("Agua", LedgerRules.CleanCategoryName(" Agua "));

        var ex = Assert.Throws<LedgerCategoryException>(
            () => LedgerRules.CleanCategoryName(new string('a', LedgerRules.CategoryNameMaxLength + 1)));
        Assert.Equal(LedgerCategoryErrorCode.NameTooLong, ex.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EntryDescription_Empty_IsArgumentException(string? description)
    {
        var ex = Assert.Throws<ArgumentException>(() => LedgerRules.CleanEntryDescription(description));
        Assert.Equal("description", ex.ParamName);
    }

    [Fact]
    public void EntryDescription_IsTrimmed_AndOverLimit_IsArgumentException()
    {
        var atLimit = new string('d', LedgerRules.CashEntryDescriptionMaxLength);
        Assert.Equal(atLimit, LedgerRules.CleanEntryDescription("  " + atLimit));

        var ex = Assert.Throws<ArgumentException>(
            () => LedgerRules.CleanEntryDescription(atLimit + "d"));
        Assert.Equal("description", ex.ParamName);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1.001")]
    [InlineData("-0.005")]
    public void EntryAmount_ZeroOrMoreThanTwoDecimals_IsArgumentException(string amount)
    {
        var ex = Assert.Throws<ArgumentException>(
            () => LedgerRules.ValidateEntryAmount(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal("amount", ex.ParamName);
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData("-25.50")]
    public void EntryAmount_Valid_IsAccepted(string amount)
    {
        LedgerRules.ValidateEntryAmount(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ExportRange_Inverted_IsInvalid()
    {
        var ex = Assert.Throws<LedgerExportException>(
            () => LedgerRules.ValidateExportRange(new DateOnly(2026, 3, 1), new DateOnly(2026, 2, 28)));
        Assert.Equal(LedgerExportErrorCode.InvalidRange, ex.Code);
    }

    [Fact]
    public void ExportRange_SameDay_AndExactlyTwoYears_AreAccepted()
    {
        LedgerRules.ValidateExportRange(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1));
        LedgerRules.ValidateExportRange(new DateOnly(2025, 1, 1), new DateOnly(2026, 12, 31));
    }

    [Fact]
    public void ExportRange_OneDayOverTwoYears_IsTooLong()
    {
        var ex = Assert.Throws<LedgerExportException>(
            () => LedgerRules.ValidateExportRange(new DateOnly(2025, 1, 1), new DateOnly(2027, 1, 1)));
        Assert.Equal(LedgerExportErrorCode.RangeTooLong, ex.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void SenderEmail_Empty_IsNull(string? email)
    {
        Assert.Null(LedgerRules.CleanSenderEmail(email));
    }

    [Fact]
    public void SenderEmail_IsTrimmedLowercased_AndCut()
    {
        Assert.Equal("ana@example.org", LedgerRules.CleanSenderEmail("  Ana@Example.ORG "));

        var longEmail = new string('a', LedgerRules.SenderEmailMaxLength + 10);
        Assert.Equal(LedgerRules.SenderEmailMaxLength, LedgerRules.CleanSenderEmail(longEmail)!.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n ")]
    public void DocumentNotes_Empty_IsNull(string? notes)
    {
        Assert.Null(LedgerRules.CleanDocumentNotes(notes));
    }

    [Fact]
    public void DocumentNotes_AreTrimmed_AndCut()
    {
        Assert.Equal("Factura de luz", LedgerRules.CleanDocumentNotes("  Factura de luz  "));

        var longNotes = new string('n', LedgerRules.DocumentNotesMaxLength + 1);
        Assert.Equal(new string('n', LedgerRules.DocumentNotesMaxLength), LedgerRules.CleanDocumentNotes(longNotes));
    }
}
