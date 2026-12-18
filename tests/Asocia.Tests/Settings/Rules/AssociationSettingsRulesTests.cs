using Asocia.Core.Settings;

namespace Asocia.Tests.Settings.Rules;

// Validación del logo de Ajustes → Asociación: sin base de datos ni disco.
public sealed class AssociationSettingsRulesTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00];

    [Fact]
    public void NoLogo_ReturnsNull()
    {
        Assert.Null(AssociationSettingsRules.ValidateLogo(null));
    }

    [Fact]
    public void ValidPng_ReturnsContentType()
    {
        Assert.Equal(
            AssociationLogo.PngContentType,
            AssociationSettingsRules.ValidateLogo(new AssociationLogoUpload(Png, "logo.png")));
    }

    [Fact]
    public void EmptyFile_IsTooBig()
    {
        var ex = Assert.Throws<AssociationSettingsException>(
            () => AssociationSettingsRules.ValidateLogo(new AssociationLogoUpload([], "logo.png")));
        Assert.Equal(AssociationSettingsErrorCode.LogoTooBig, ex.Code);
    }

    [Fact]
    public void OverMaxBytes_IsTooBig()
    {
        var content = new byte[AssociationLogo.MaxBytes + 1];
        Png.CopyTo(content, 0);

        var ex = Assert.Throws<AssociationSettingsException>(
            () => AssociationSettingsRules.ValidateLogo(new AssociationLogoUpload(content, "logo.png")));
        Assert.Equal(AssociationSettingsErrorCode.LogoTooBig, ex.Code);
    }

    [Fact]
    public void ExactlyMaxBytes_IsAccepted()
    {
        var content = new byte[AssociationLogo.MaxBytes];
        Png.CopyTo(content, 0);

        Assert.Equal(
            AssociationLogo.PngContentType,
            AssociationSettingsRules.ValidateLogo(new AssociationLogoUpload(content, "logo.png")));
    }

    [Theory]
    [InlineData("logo.gif")]
    [InlineData("logo.jpg")]
    [InlineData("logo")]
    public void WrongFormat_IsInvalidType(string fileName)
    {
        var ex = Assert.Throws<AssociationSettingsException>(
            () => AssociationSettingsRules.ValidateLogo(new AssociationLogoUpload(Png, fileName)));
        Assert.Equal(AssociationSettingsErrorCode.LogoInvalidType, ex.Code);
    }

    [Fact]
    public void ExecutableRenamedToPng_IsInvalidType()
    {
        byte[] exe = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00];

        var ex = Assert.Throws<AssociationSettingsException>(
            () => AssociationSettingsRules.ValidateLogo(new AssociationLogoUpload(exe, "logo.png")));
        Assert.Equal(AssociationSettingsErrorCode.LogoInvalidType, ex.Code);
    }
}
