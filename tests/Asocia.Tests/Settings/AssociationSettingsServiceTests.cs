using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Settings;

// IAssociationSettingsService con SQLite real y datos inventados: lectura
// con zonas horarias, guardado de textos y logo y sus códigos de error.
public sealed class AssociationSettingsServiceTests : IDisposable
{
    private static readonly byte[] Png =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x08, 0x02, 0x00, 0x00, 0x00, 0x90, 0x77, 0x53, 0xDE,
        0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82,
    ];

    private static readonly byte[] FakeExe = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00];

    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory()
    {
        var factory = new AsociaWebFactory(_data.Path);
        _ = factory.CreateClient();
        return factory;
    }

    private static AssociationSettingsUpdateCommand Command(
        string? name = "Colla Inventada",
        string? shortName = null,
        string? taxId = null,
        string? contactEmail = null,
        string? culture = "es",
        string? timeZone = "Europe/Madrid",
        int? anonymizeAfterYears = null,
        AssociationLogoUpload? logo = null) =>
        new(name, shortName, taxId, contactEmail, culture, timeZone, anonymizeAfterYears, logo);

    [Fact]
    public async Task GetAsync_ReturnsSettingsWithTimeZones_AndEuropeMadridFirst()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAssociationSettingsService>();

        var details = await service.GetAsync();

        Assert.Equal("Asocia", details.Name);
        Assert.False(details.HasLogo);
        Assert.NotEmpty(details.TimeZones);
        Assert.Equal(AssociationTimeZones.Pinned, details.TimeZones[0].Id);
        Assert.Single(details.TimeZones, z => z.Id == AssociationTimeZones.Pinned);
    }

    [Fact]
    public async Task SaveAsync_TrimsAndStoresTheSettings()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAssociationSettingsService>();

        await service.SaveAsync(Command(
            name: "  Colla Inventada  ",
            shortName: "  Colla  ",
            taxId: "  G00000000  ",
            contactEmail: "  contacte@colla-inventada.test  ",
            culture: "ca",
            anonymizeAfterYears: 3));

        var details = await service.GetAsync();
        Assert.Equal("Colla Inventada", details.Name);
        Assert.Equal("Colla", details.ShortName);
        Assert.Equal("G00000000", details.TaxId);
        Assert.Equal("contacte@colla-inventada.test", details.ContactEmail);
        Assert.Equal("ca", details.DefaultCulture);
        Assert.Equal(3, details.AnonymizeAfterYears);

        using var check = factory.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var row = await db.AssociationSettings.SingleAsync();
        Assert.Equal(factory.Time.GetUtcNow().UtcDateTime, row.UpdatedAtUtc);
    }

    [Fact]
    public async Task SaveAsync_WithLogo_WritesTheFile_AndReplacesThePreviousOne()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAssociationSettingsService>();

        await service.SaveAsync(Command(logo: new AssociationLogoUpload(Png, "logo.png")));
        var first = await service.GetAsync();
        Assert.True(first.HasLogo);

        string firstFile;
        using (var check = factory.Services.CreateScope())
        {
            var db = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
            firstFile = (await db.AssociationSettings.SingleAsync()).LogoFileName!;
        }

        Assert.True(System.IO.File.Exists(System.IO.Path.Combine(_data.Path, "uploads", firstFile)));

        await service.SaveAsync(Command(logo: new AssociationLogoUpload(Png, "LOGO.PNG")));
        var second = await service.GetAsync();
        Assert.True(second.HasLogo);

        string secondFile;
        using (var check = factory.Services.CreateScope())
        {
            var db = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
            secondFile = (await db.AssociationSettings.SingleAsync()).LogoFileName!;
        }

        Assert.NotEqual(firstFile, secondFile);
        Assert.True(System.IO.File.Exists(System.IO.Path.Combine(_data.Path, "uploads", secondFile)));
        Assert.False(System.IO.File.Exists(System.IO.Path.Combine(_data.Path, "uploads", firstFile)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SaveAsync_WithoutName_ThrowsNameRequired(string name)
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAssociationSettingsService>();

        var error = await Assert.ThrowsAsync<AssociationSettingsException>(
            () => service.SaveAsync(Command(name: name)));
        Assert.Equal(AssociationSettingsErrorCode.NameRequired, error.Code);
    }

    [Fact]
    public async Task SaveAsync_InvalidEmail_ThrowsContactEmailInvalid()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAssociationSettingsService>();

        var error = await Assert.ThrowsAsync<AssociationSettingsException>(
            () => service.SaveAsync(Command(contactEmail: "no-es-un-email")));
        Assert.Equal(AssociationSettingsErrorCode.ContactEmailInvalid, error.Code);
    }

    [Fact]
    public async Task SaveAsync_InvalidCulture_ThrowsCultureInvalid()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAssociationSettingsService>();

        var error = await Assert.ThrowsAsync<AssociationSettingsException>(
            () => service.SaveAsync(Command(culture: "fr")));
        Assert.Equal(AssociationSettingsErrorCode.CultureInvalid, error.Code);
    }

    [Fact]
    public async Task SaveAsync_UnknownTimeZone_ThrowsTimeZoneInvalid()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAssociationSettingsService>();

        var error = await Assert.ThrowsAsync<AssociationSettingsException>(
            () => service.SaveAsync(Command(timeZone: "Marte/Olympus")));
        Assert.Equal(AssociationSettingsErrorCode.TimeZoneInvalid, error.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    [InlineData(-1)]
    public async Task SaveAsync_AnonymizeYearsOutOfRange_ThrowsItsCode(int years)
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAssociationSettingsService>();

        var error = await Assert.ThrowsAsync<AssociationSettingsException>(
            () => service.SaveAsync(Command(anonymizeAfterYears: years)));
        Assert.Equal(AssociationSettingsErrorCode.AnonymizeAfterYearsInvalid, error.Code);
    }

    [Fact]
    public async Task SaveAsync_ExeRenamedToPng_ThrowsLogoInvalidType()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAssociationSettingsService>();

        var error = await Assert.ThrowsAsync<AssociationSettingsException>(
            () => service.SaveAsync(Command(logo: new AssociationLogoUpload(FakeExe, "logo.png"))));
        Assert.Equal(AssociationSettingsErrorCode.LogoInvalidType, error.Code);
    }

    [Fact]
    public async Task SaveAsync_LogoBiggerThanOneMb_ThrowsLogoTooBig()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAssociationSettingsService>();
        var big = new byte[AssociationLogo.MaxBytes + 1];
        Array.Copy(Png, big, Png.Length);

        var error = await Assert.ThrowsAsync<AssociationSettingsException>(
            () => service.SaveAsync(Command(logo: new AssociationLogoUpload(big, "logo.png"))));
        Assert.Equal(AssociationSettingsErrorCode.LogoTooBig, error.Code);
    }
}
