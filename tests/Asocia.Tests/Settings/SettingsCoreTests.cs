using System.Globalization;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Settings;

public sealed class SettingsProviderTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private WebApplicationFactory<Program> CreateFactory(string defaultCulture) =>
        new AsociaWebFactory(_data.Path).WithWebHostBuilder(builder =>
            builder.UseSetting("Asocia:DefaultCulture", defaultCulture));

    [Fact]
    public async Task GetAsync_CreatesRow_WithConfiguredDefaults()
    {
        using var factory = CreateFactory("ca");

        IAssociationSettingsProvider provider;
        using (var scope = factory.Services.CreateScope())
        {
            provider = scope.ServiceProvider.GetRequiredService<IAssociationSettingsProvider>();
        }

        var settings = await provider.GetAsync();

        Assert.Equal(1, settings.Id);
        Assert.Equal("Asocia", settings.Name);
        Assert.Equal("ca", settings.DefaultCulture);
        Assert.Equal("Europe/Madrid", settings.TimeZoneId);
    }

    [Fact]
    public async Task GetAsync_ReturnsCachedValue_UntilInvalidated()
    {
        using var factory = CreateFactory("es");

        IAssociationSettingsProvider provider;
        using (var scope = factory.Services.CreateScope())
        {
            provider = scope.ServiceProvider.GetRequiredService<IAssociationSettingsProvider>();
            var first = await provider.GetAsync();
            Assert.Equal("Asocia", first.Name);

            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            db.AssociationSettings.Single(s => s.Id == 1).Name = "Canvi directe a la base de dades";
            await db.SaveChangesAsync();

            Assert.Equal("Asocia", (await provider.GetAsync()).Name);

            provider.Invalidate();
            Assert.Equal("Canvi directe a la base de dades", (await provider.GetAsync()).Name);
        }
    }
}

public sealed class AssociationLogoUnitTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00];

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00];

    [Theory]
    [InlineData("logo.png", AssociationLogo.PngContentType)]
    [InlineData("LOGO.PNG", AssociationLogo.PngContentType)]
    public void DetectPng_BySignature(string fileName, string expected)
    {
        Assert.Equal(expected, AssociationLogo.DetectContentType(fileName, Png));
    }

    [Theory]
    [InlineData("foto.jpg")]
    [InlineData("foto.jpeg")]
    public void DetectJpeg_BySignature(string fileName)
    {
        Assert.Equal(AssociationLogo.JpegContentType, AssociationLogo.DetectContentType(fileName, Jpeg));
    }

    [Fact]
    public void DetectSvg_ByMarkup()
    {
        var svg = System.Text.Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><svg xmlns=\"http://www.w3.org/2000/svg\"></svg>");
        Assert.Equal(AssociationLogo.SvgContentType, AssociationLogo.DetectContentType("logo.svg", svg));
    }

    [Fact]
    public void ExeRenamedToPng_IsRejected()
    {
        var exe = new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00 };
        Assert.Null(AssociationLogo.DetectContentType("logo.png", exe));
    }

    [Fact]
    public void PngBytes_WithJpgExtension_AreRejected()
    {
        Assert.Null(AssociationLogo.DetectContentType("logo.jpg", Png));
    }

    [Fact]
    public void UnknownExtension_IsRejected()
    {
        Assert.Null(AssociationLogo.DetectContentType("logo.gif", Png));
    }
}

public sealed class SettingsResourcesTests
{
    private static string RepoFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Asocia.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return Path.Combine(dir.FullName, relative);
    }

    private static List<string> ResxKeys(string relative)
    {
        var doc = System.Xml.Linq.XDocument.Load(RepoFile(relative));
        return doc.Root!
            .Elements("data")
            .Select(e => e.Attribute("name")!.Value)
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();
    }

    [Fact]
    public void Spanish_AndCatalan_HaveSameKeys()
    {
        const string Base = "src/Asocia.Web/Resources/Settings/SettingsText";
        var es = ResxKeys(Base + ".resx");
        var ca = ResxKeys(Base + ".ca.resx");

        Assert.NotEmpty(es);
        Assert.Equal(es, ca);
    }
}
