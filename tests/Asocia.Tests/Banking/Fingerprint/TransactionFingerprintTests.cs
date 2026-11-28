using Asocia.Core.Banking;

namespace Asocia.Tests.Banking.Fingerprint;

public sealed class TransactionFingerprintTests
{
    private const string Iban = "ES00 0000 0000 0000 0000 0000";

    private static string Compute(
        decimal amount = 60m,
        decimal? balance = 1250.70m,
        string movement = "TRANSF AL SEU FAVOR",
        string details = "QUOTA 2027 SOCI 112",
        int occurrence = 0) =>
        TransactionFingerprint.Compute(
            Iban,
            new DateOnly(2027, 2, 20),
            new DateOnly(2027, 2, 20),
            amount,
            balance,
            movement,
            details,
            occurrence);

    [Fact]
    public void SameMovementInTwoExtracts_HasSameFingerprint()
    {
        Assert.Equal(Compute(), Compute());
    }

    [Fact]
    public void Fingerprint_IsLowercaseHexSha256()
    {
        var fingerprint = Compute();

        Assert.Equal(64, fingerprint.Length);
        Assert.Matches("^[0-9a-f]{64}$", fingerprint);
    }

    [Fact]
    public void MovementsDifferingOnlyInBalance_HaveDifferentFingerprints()
    {
        Assert.NotEqual(Compute(balance: 1250.70m), Compute(balance: 1190.70m));
    }

    [Fact]
    public void IdenticalRowsInSameFile_HaveDifferentFingerprints()
    {
        Assert.NotEqual(Compute(occurrence: 0), Compute(occurrence: 1));
    }

    [Fact]
    public void Normalization_IgnoresCaseAccentsAndRepeatedSpaces()
    {
        var plain = Compute(movement: "TRANSF AL SEU FAVOR", details: "QUOTA 2027 SOCI 112");
        var messy = Compute(movement: "  transf   al seu favor ", details: "quota  2027  soci 112");

        Assert.Equal(plain, messy);
        Assert.Equal("TRANSF AL SEU FAVOR", TransactionFingerprint.Normalize("  transf   al seu favor "));
        Assert.Equal("ASSEGURANCA LOCAL", TransactionFingerprint.Normalize("Assegurança  local"));
    }

    [Fact]
    public void DifferentAmounts_HaveDifferentFingerprints()
    {
        Assert.NotEqual(Compute(amount: 60m), Compute(amount: -45.20m));
    }

    [Fact]
    public void IbanWithoutSpaces_MatchesSpacedIban()
    {
        var spaced = TransactionFingerprint.Compute(
            "ES00 0000 0000 0000 0000 0000",
            new DateOnly(2027, 2, 20),
            new DateOnly(2027, 2, 20),
            60m,
            1250.70m,
            "TRASPAS",
            "QUOTA",
            0);
        var compact = TransactionFingerprint.Compute(
            "es0000000000000000000000",
            new DateOnly(2027, 2, 20),
            new DateOnly(2027, 2, 20),
            60m,
            1250.70m,
            "TRASPAS",
            "QUOTA",
            0);

        Assert.Equal(spaced, compact);
    }
}
