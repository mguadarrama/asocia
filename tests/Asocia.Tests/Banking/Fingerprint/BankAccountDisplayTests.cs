using Asocia.Core.Banking;

namespace Asocia.Tests.Banking.Fingerprint;

public sealed class BankAccountDisplayTests
{
    [Fact]
    public void MasksIban_KeepingFirstTwoAndLastFour()
    {
        Assert.Equal("ES•• •••• … 0000", BankAccountDisplay.MaskIban("ES0000000000000000000000"));
    }

    [Fact]
    public void MasksIban_IgnoresSpaces()
    {
        Assert.Equal("ES•• •••• … 0000", BankAccountDisplay.MaskIban("ES00 0000 0000 0000 0000 0000"));
    }

    [Fact]
    public void MasksIban_TooShort_ReturnsPlaceholder()
    {
        Assert.Equal("••••", BankAccountDisplay.MaskIban("123"));
    }
}
