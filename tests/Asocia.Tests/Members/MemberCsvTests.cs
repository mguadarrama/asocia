using System.Text;
using Asocia.Core.Members;

namespace Asocia.Tests.Members;

public sealed class MemberCsvTests
{
    private static Member SampleMember(
        int number = 7, string firstName = "Núria", string lastName = "Ferrer Casals") =>
        new()
        {
            MemberNumber = number,
            FirstName = firstName,
            LastName = lastName,
            Email = "socia7@example.org",
            Phone = "600111222",
            JoinedOn = new DateOnly(2027, 1, 10),
            SecurityStamp = Guid.NewGuid().ToString("N"),
        };

    [Fact]
    public void Export_StartsWithBom_UsesSemicolons_AndKeepsAccents()
    {
        var bytes = MemberCsvExporter.Export([SampleMember(), SampleMember(8, "Pau", "Vidal Rius")]);

        Assert.Equal(0xEF, bytes[0]);
        Assert.Equal(0xBB, bytes[1]);
        Assert.Equal(0xBF, bytes[2]);

        var text = Encoding.UTF8.GetString(bytes);
        Assert.Contains("MemberNumber;FirstName;LastName;Email;Phone;NationalId;JoinedOn", text, StringComparison.Ordinal);
        Assert.Contains("7;Núria;Ferrer Casals;socia7@example.org;600111222;;10/01/2027", text, StringComparison.Ordinal);
        Assert.DoesNotContain(",Núria,", text, StringComparison.Ordinal);
    }

    // Las columnas que ya no se guardan desaparecen de la exportación.
    [Fact]
    public void Export_DoesNotIncludeRemovedColumns()
    {
        var text = Encoding.UTF8.GetString(MemberCsvExporter.Export([SampleMember()]));

        Assert.DoesNotContain("BirthDate", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Address", text, StringComparison.Ordinal);
        Assert.Equal(
            "MemberNumber;FirstName;LastName;Email;Phone;NationalId;JoinedOn;Alias;CoHolderName;Notes",
            text.Split('\n')[0].TrimEnd('\r').TrimStart('\uFEFF'));
    }

    [Fact]
    public void Export_RoundTripsThroughParser()
    {
        var bytes = MemberCsvExporter.Export([SampleMember()]);
        var text = MemberCsvParser.Decode(bytes);

        var separator = MemberCsvParser.DetectSeparator(text.Split('\n')[0]);
        var records = MemberCsvParser.SplitRecords(text, separator);

        Assert.Equal(';', separator);
        Assert.Equal(2, records.Count);
        Assert.Equal("7", records[1].Fields[0].Trim());
        Assert.Equal("Núria", records[1].Fields[1].Trim());
    }

    [Fact]
    public void Decode_Windows1252Bytes_KeepsAccents()
    {
        // "Júlia": la ú es 0xFA en Windows-1252 (secuencia inválida en UTF-8).
        var bytes = new byte[] { 0x4A, 0xFA, 0x6C, 0x69, 0x61 };

        Assert.Equal("Júlia", MemberCsvParser.Decode(bytes));
    }

    [Theory]
    // Valores que Excel interpretaria como formulas: se neutralizan con
    // un apostrofo inicial (OWASP), que Excel no muestra.
    [InlineData("=HYPERLINK(\"http://mal.example\";\"clic\")", "\"'=HYPERLINK(")]
    [InlineData("+cmd|' /C calc'!A0", "'+cmd|")]
    [InlineData("-1+1", "'-1+1")]
    [InlineData("@SUM(1+1)", "'@SUM(1+1)")]
    [InlineData("\t238917", "'\t238917")]
    public void Export_PrefixesFormulaLikeValues_WithApostrophe(string value, string expectedFragment)
    {
        var text = Encoding.UTF8.GetString(MemberCsvExporter.Export([SampleMember(firstName: value)]));

        Assert.Contains(expectedFragment, text, StringComparison.Ordinal);
    }

    [Fact]
    public void Export_PrefixesPhoneStartingWithPlus_WithApostrophe()
    {
        var member = SampleMember();
        member.Phone = "+34 600111222";
        var text = Encoding.UTF8.GetString(MemberCsvExporter.Export([member]));

        Assert.Contains("'+34 600111222", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Export_LeavesNormalValues_Untouched()
    {
        var text = Encoding.UTF8.GetString(MemberCsvExporter.Export([SampleMember()]));

        Assert.Contains(";Núria;", text, StringComparison.Ordinal);
        Assert.DoesNotContain(";'Núria", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Parser_HandlesQuotes_Commas_AndMultilineRecords()
    {
        const string content = "MemberNumber;FirstName;LastName;Email;Phone;NationalId;JoinedOn;Notes\n"
            + "103;\"Núria, Maria\";\"Ferrer \"\"La Vila\"\" Casals\";socia@example.org;;;20/02/2027;\"Carrer Nou\n5, Girona\"";

        var records = MemberCsvParser.SplitRecords(content, ';');

        Assert.Equal(2, records.Count);
        Assert.Equal("Núria, Maria", records[1].Fields[1]);
        Assert.Equal("Ferrer \"La Vila\" Casals", records[1].Fields[2]);
        Assert.Equal("Carrer Nou\n5, Girona", records[1].Fields[7]);
    }

    [Fact]
    public void DetectSeparator_PrefersSemicolons_AndFallsBackToCommas()
    {
        Assert.Equal(';', MemberCsvParser.DetectSeparator("MemberNumber;FirstName;LastName"));
        Assert.Equal(',', MemberCsvParser.DetectSeparator("MemberNumber,FirstName,LastName"));
    }

    [Theory]
    [InlineData("12/05/1985", 1985, 5, 12)]
    [InlineData("1988-07-07", 1988, 7, 7)]
    public void TryParseMemberDate_AcceptsBothFormats(string value, int year, int month, int day)
    {
        Assert.True(MemberCsvParser.TryParseMemberDate(value, out var date));
        Assert.Equal(new DateOnly(year, month, day), date);
    }

    [Theory]
    [InlineData("32/13/2020")]
    [InlineData("no es una fecha")]
    [InlineData("")]
    public void TryParseMemberDate_RejectsInvalidValues(string value)
    {
        Assert.False(MemberCsvParser.TryParseMemberDate(value, out _));
    }

    [Fact]
    public void TryParseMemberDate_RejectsEmpty_WhenFieldIsRequired()
    {
        Assert.False(MemberCsvParser.TryParseMemberDate(null, out _));
    }
}
