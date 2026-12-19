using Asocia.Core.Settings;
using Asocia.Tests.Support;

namespace Asocia.Tests.Settings.UseCases;

// AssociationSettingsService de Core con adaptadores falsos: sin SQLite ni
// disco. AssociationSettingsServiceTests prueba con la base de datos real la
// lectura y el guardado en la base de datos y en disco.
public sealed class AssociationSettingsUseCaseTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00];

    private readonly FakeAssociationSettingsRepository _repository = new();
    private readonly FakeLogoStorage _storage = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeSettingsProvider _provider = new(new AssociationSettings { Id = 1, Name = "Entitat Inventada" });
    private readonly FakeTimeProvider _time = new();

    private AssociationSettingsService CreateService() =>
        new(_repository, _storage, _unitOfWork, _provider, _time);

    private static AssociationSettingsUpdateCommand Command(
        string? name = "  Entitat Nova  ", AssociationLogoUpload? logo = null) =>
        new(name, " ENV ", null, "  contacte@example.org ", "ca", "Europe/Madrid", 6, logo);

    [Fact]
    public async Task Save_WithoutRow_CreatesItTrimsAndInvalidatesCache()
    {
        await CreateService().SaveAsync(Command());

        var row = Assert.IsType<AssociationSettings>(_repository.Row);
        Assert.True(_repository.Added);
        Assert.Equal(1, row.Id);
        Assert.Equal("Entitat Nova", row.Name);
        Assert.Equal("ENV", row.ShortName);
        Assert.Null(row.TaxId);
        Assert.Equal("contacte@example.org", row.ContactEmail);
        Assert.Equal("ca", row.DefaultCulture);
        Assert.Equal(6, row.AnonymizeAfterYears);
        Assert.Equal(_time.GetUtcNow().UtcDateTime, row.UpdatedAtUtc);
        Assert.Equal(1, _unitOfWork.SaveCount);
        Assert.Equal(1, _provider.Invalidations);
        Assert.Empty(_storage.Files);
    }

    [Fact]
    public async Task Save_NullPublicHomeFields_KeepCurrentValues()
    {
        _repository.Row = new AssociationSettings
        {
            Id = 1,
            Name = "Anterior",
            EntityKind = EntityKind.Cooperative,
            PublicHomeEnabled = true,
            PublicPresentationEs = "Presentación inventada",
            PublicPhone = "600000000",
        };

        await CreateService().SaveAsync(Command());

        var row = _repository.Row;
        Assert.False(_repository.Added);
        Assert.Equal(EntityKind.Cooperative, row.EntityKind);
        Assert.True(row.PublicHomeEnabled);
        Assert.Equal("Presentación inventada", row.PublicPresentationEs);
        Assert.Equal("600000000", row.PublicPhone);
    }

    [Fact]
    public async Task Save_EmptyName_ThrowsAndSavesNothing()
    {
        var ex = await Assert.ThrowsAsync<AssociationSettingsException>(
            () => CreateService().SaveAsync(Command(name: "   ")));

        Assert.Equal(AssociationSettingsErrorCode.NameRequired, ex.Code);
        Assert.Null(_repository.Row);
        Assert.Equal(0, _unitOfWork.SaveCount);
        Assert.Equal(0, _provider.Invalidations);
    }

    // Cada dato inválido lanza su código y no guarda nada.
    [Theory]
    [InlineData("name-empty", AssociationSettingsErrorCode.NameRequired)]
    [InlineData("name-blank", AssociationSettingsErrorCode.NameRequired)]
    [InlineData("email", AssociationSettingsErrorCode.ContactEmailInvalid)]
    [InlineData("culture", AssociationSettingsErrorCode.CultureInvalid)]
    [InlineData("time-zone", AssociationSettingsErrorCode.TimeZoneInvalid)]
    [InlineData("years-0", AssociationSettingsErrorCode.AnonymizeAfterYearsInvalid)]
    [InlineData("years-101", AssociationSettingsErrorCode.AnonymizeAfterYearsInvalid)]
    [InlineData("years-negative", AssociationSettingsErrorCode.AnonymizeAfterYearsInvalid)]
    [InlineData("logo-exe", AssociationSettingsErrorCode.LogoInvalidType)]
    [InlineData("logo-big", AssociationSettingsErrorCode.LogoTooBig)]
    public async Task Save_InvalidField_ThrowsItsCodeAndSavesNothing(
        string field, AssociationSettingsErrorCode expected)
    {
        byte[] fakeExe = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00];
        var big = new byte[AssociationLogo.MaxBytes + 1];
        Array.Copy(Png, big, Png.Length);
        var command = new AssociationSettingsUpdateCommand(
            Name: field switch { "name-empty" => "", "name-blank" => "   ", _ => "Colla Inventada" },
            ShortName: null,
            TaxId: null,
            ContactEmail: field == "email" ? "no-es-un-email" : null,
            DefaultCulture: field == "culture" ? "fr" : "es",
            TimeZoneId: field == "time-zone" ? "Marte/Olympus" : "Europe/Madrid",
            AnonymizeAfterYears: field switch
            {
                "years-0" => 0,
                "years-101" => 101,
                "years-negative" => -1,
                _ => null,
            },
            Logo: field switch
            {
                "logo-exe" => new AssociationLogoUpload(fakeExe, "logo.png"),
                "logo-big" => new AssociationLogoUpload(big, "logo.png"),
                _ => null,
            });

        var ex = await Assert.ThrowsAsync<AssociationSettingsException>(
            () => CreateService().SaveAsync(command));

        Assert.Equal(expected, ex.Code);
        Assert.Null(_repository.Row);
        Assert.Empty(_storage.Files);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Save_WithLogo_StoresNewFileAndDeletesPrevious()
    {
        _repository.Row = new AssociationSettings { Id = 1, Name = "Anterior", LogoFileName = "logo-antic.png" };

        await CreateService().SaveAsync(Command(logo: new AssociationLogoUpload(Png, "logo.png")));

        var stored = Assert.Single(_storage.Files);
        Assert.StartsWith("logo-", stored.Key, StringComparison.Ordinal);
        Assert.EndsWith(".png", stored.Key, StringComparison.Ordinal);
        Assert.Equal(Png, stored.Value);
        Assert.Equal(stored.Key, _repository.Row.LogoFileName);
        Assert.Equal(["logo-antic.png"], _storage.Deleted);
        Assert.Equal(1, _unitOfWork.SaveCount);
        Assert.Equal(1, _provider.Invalidations);
    }

    [Fact]
    public async Task Save_WithLogo_WhenSaveFails_RemovesNewFileAndKeepsPrevious()
    {
        _repository.Row = new AssociationSettings { Id = 1, Name = "Anterior", LogoFileName = "logo-antic.png" };
        _unitOfWork.FailOnSave = new InvalidOperationException("fallo inventado");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateService().SaveAsync(Command(logo: new AssociationLogoUpload(Png, "logo.png"))));

        Assert.Empty(_storage.Files);
        var deleted = Assert.Single(_storage.Deleted);
        Assert.NotEqual("logo-antic.png", deleted);
        Assert.Equal(0, _provider.Invalidations);
    }

    [Fact]
    public async Task Save_InvalidLogo_ThrowsBeforeTouchingStorage()
    {
        var ex = await Assert.ThrowsAsync<AssociationSettingsException>(
            () => CreateService().SaveAsync(Command(logo: new AssociationLogoUpload([1, 2, 3], "logo.png"))));

        Assert.Equal(AssociationSettingsErrorCode.LogoInvalidType, ex.Code);
        Assert.Empty(_storage.Files);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task SaveLogo_KeepsTheRestOfTheSettings()
    {
        _provider.Settings = new AssociationSettings
        {
            Id = 1,
            Name = "Entitat Inventada",
            ShortName = "EI",
            DefaultCulture = "ca",
            TimeZoneId = "Europe/Madrid",
            EntityKind = EntityKind.Cooperative,
            AnonymizeAfterYears = 4,
        };
        _repository.Row = new AssociationSettings { Id = 1, Name = "Entitat Inventada" };

        await CreateService().SaveLogoAsync(new AssociationLogoUpload(Png, "logo.png"));

        var row = _repository.Row;
        Assert.Equal("EI", row.ShortName);
        Assert.Equal("ca", row.DefaultCulture);
        Assert.Equal(EntityKind.Cooperative, row.EntityKind);
        Assert.Equal(4, row.AnonymizeAfterYears);
        Assert.NotNull(row.LogoFileName);
        Assert.Single(_storage.Files);
    }

    [Fact]
    public async Task Get_ReadsFromProviderWithTimeZones()
    {
        _provider.Settings = new AssociationSettings { Id = 1, Name = "Entitat Inventada", LogoFileName = "logo-x.png" };

        var details = await CreateService().GetAsync();

        Assert.Equal("Entitat Inventada", details.Name);
        Assert.True(details.HasLogo);
        Assert.Equal("Europe/Madrid", details.TimeZones[0].Id);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }
}
