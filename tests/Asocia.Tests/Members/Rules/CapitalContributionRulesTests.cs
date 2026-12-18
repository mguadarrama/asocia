using System.Globalization;
using Asocia.Core.Members;

namespace Asocia.Tests.Members.Rules;

// Reglas puras del capital social: sin base de datos ni servidor.
public sealed class CapitalContributionRulesTests
{
    [Fact]
    public void Amount_Zero_IsRejected()
    {
        var ex = Assert.Throws<CapitalContributionException>(() => CapitalContributionRules.ValidateAmount(0m));
        Assert.Equal(CapitalErrorCode.AmountZero, ex.Code);
    }

    [Theory]
    [InlineData("10.001")]
    [InlineData("-0.005")]
    public void Amount_WithMoreThanTwoDecimals_IsRejected(string amount)
    {
        var ex = Assert.Throws<CapitalContributionException>(
            () => CapitalContributionRules.ValidateAmount(decimal.Parse(amount, CultureInfo.InvariantCulture)));
        Assert.Equal(CapitalErrorCode.AmountDecimals, ex.Code);
    }

    [Theory]
    [InlineData("150")]
    [InlineData("-50.25")]
    public void Amount_Valid_IsReturned(string amount)
    {
        var value = decimal.Parse(amount, CultureInfo.InvariantCulture);
        Assert.Equal(value, CapitalContributionRules.ValidateAmount(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Concept_Empty_IsNull(string? concept)
    {
        Assert.Null(CapitalContributionRules.ValidateConcept(concept));
    }

    [Fact]
    public void Concept_IsTrimmed_AndAtLimit_IsAccepted()
    {
        Assert.Equal("Aportación", CapitalContributionRules.ValidateConcept("  Aportación "));

        var atLimit = new string('c', CapitalContributionRules.ConceptMaxLength);
        Assert.Equal(atLimit, CapitalContributionRules.ValidateConcept(" " + atLimit + " "));
    }

    [Fact]
    public void Concept_OverLimit_IsTooLong()
    {
        var ex = Assert.Throws<CapitalContributionException>(
            () => CapitalContributionRules.ValidateConcept(new string('c', CapitalContributionRules.ConceptMaxLength + 1)));
        Assert.Equal(CapitalErrorCode.ConceptTooLong, ex.Code);
    }
}
