using Asocia.Core.Members;

namespace Asocia.Tests.Members.Rules;

// Reglas puras del registro que antes vivían en el servicio: anonimizado,
// normalización y comprobación de longitudes. Sin base de datos.
public sealed class MemberRulesNormalizationTests
{
    [Fact]
    public void EnsureNotAnonymized_AnonymizedMember_Throws()
    {
        var member = new Member { AnonymizedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) };

        var ex = Assert.Throws<MemberValidationException>(() => MemberRules.EnsureNotAnonymized(member));
        var violation = Assert.Single(ex.Violations);
        Assert.Equal(MemberRuleCode.Anonymized, violation.Code);
        Assert.Equal(string.Empty, violation.Field);
    }

    [Fact]
    public void EnsureNotAnonymized_RegularMember_DoesNotThrow()
    {
        MemberRules.EnsureNotAnonymized(new Member());
    }

    [Fact]
    public void Normalize_TrimsTexts_AndBlanksBecomeNull()
    {
        var member = new Member
        {
            FirstName = "  Ana ",
            LastName = " Pérez  ",
            Email = " Ana@Example.ORG ",
            Phone = "   ",
            NationalId = " 00000000T ",
            Alias = "",
            CoHolderName = " Luis ",
            Notes = "\t",
        };

        MemberRules.Normalize(member);

        Assert.Equal("Ana", member.FirstName);
        Assert.Equal("Pérez", member.LastName);
        Assert.Equal("ana@example.org", member.Email);
        Assert.Null(member.Phone);
        Assert.Equal("00000000T", member.NationalId);
        Assert.Null(member.Alias);
        Assert.Equal("Luis", member.CoHolderName);
        Assert.Null(member.Notes);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("  ", null)]
    [InlineData(" x ", "x")]
    public void BlankToNull_TrimsOrReturnsNull(string? value, string? expected)
    {
        Assert.Equal(expected, MemberRules.BlankToNull(value));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CheckRequired_Empty_IsRequired(string value)
    {
        var violations = new List<MemberRuleViolation>();
        MemberRules.CheckRequired(violations, value, "FirstName", 5);

        var violation = Assert.Single(violations);
        Assert.Equal(new MemberRuleViolation("FirstName", MemberRuleCode.Required), violation);
    }

    [Fact]
    public void CheckRequired_AtLimit_IsAccepted_AndOverLimit_IsTooLong()
    {
        var violations = new List<MemberRuleViolation>();
        MemberRules.CheckRequired(violations, " abcde ", "FirstName", 5);
        Assert.Empty(violations);

        MemberRules.CheckRequired(violations, "abcdef", "FirstName", 5);
        Assert.Equal(new MemberRuleViolation("FirstName", MemberRuleCode.TooLong), Assert.Single(violations));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("abc")]
    public void CheckOptional_EmptyOrShort_IsAccepted(string? value)
    {
        var violations = new List<MemberRuleViolation>();
        MemberRules.CheckOptional(violations, value, "Phone", 3);
        Assert.Empty(violations);
    }

    [Fact]
    public void CheckOptional_OverLimit_IsTooLong()
    {
        var violations = new List<MemberRuleViolation>();
        MemberRules.CheckOptional(violations, "abcd", "Phone", 3);
        Assert.Equal(new MemberRuleViolation("Phone", MemberRuleCode.TooLong), Assert.Single(violations));
    }
}
