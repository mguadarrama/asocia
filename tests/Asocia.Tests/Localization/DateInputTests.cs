using System.Net;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Localization;

// Tarea 047: el campo <date-input> de las paginas y el binder de DateOnly
// trabajan con dd/mm/aaaa de punta a punta.
public sealed class DateInputTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static HttpClient NoRedirectClient(AsociaWebFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static Task<int> SeedSecretaryAsync(AsociaWebFactory factory) =>
        MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", firstName: "Secretaria",
            lastName: "Junta", number: 1, roles: AppRole.Secretary);

    [Fact]
    public async Task EditPage_FieldIsTextWithDayMonthYearValueAndAccessibleHelp()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 2,
            joinedOn: new DateOnly(2026, 1, 10), birthDate: new DateOnly(2026, 3, 5));

        var html = await MembersTestHelper.GetStringAsync(client, secretaryId, $"/Members/Edit/{memberId}");

        Assert.Contains("name=\"Input.BirthDate\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"Input_BirthDate\"", html, StringComparison.Ordinal);
        Assert.Contains("type=\"text\"", html, StringComparison.Ordinal);
        Assert.Contains("value=\"05/03/2026\"", html, StringComparison.Ordinal);
        Assert.Contains("placeholder=\"dd/mm/aaaa\"", html, StringComparison.Ordinal);
        Assert.Contains("inputmode=\"numeric\"", html, StringComparison.Ordinal);
        Assert.Contains("autocomplete=\"off\"", html, StringComparison.Ordinal);
        Assert.Contains("pattern=\"\\d{1,2}/\\d{1,2}/\\d{4}\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-describedby=\"Input_BirthDate-hint\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"Input_BirthDate-hint\"", html, StringComparison.Ordinal);
        Assert.Contains("data-val=\"true\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("type=\"date\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LeaveForm_WrittenAsDayMonthYear_IsSavedAndShownInTheSameFormat()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "baixa@example.org", number: 3, joinedOn: new DateOnly(2026, 1, 10));

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/Leave/{memberId}",
            new Dictionary<string, string?>
            {
                ["LeftOn"] = "5/3/2026",
                ["LeaveReason"] = nameof(LeaveReason.Voluntary),
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = await db.Members.AsNoTracking().SingleAsync(m => m.Id == memberId);
            Assert.Equal(new DateOnly(2026, 3, 5), member.LeftOn);
        }

        var details = await MembersTestHelper.GetStringAsync(client, secretaryId, $"/Members/Details/{memberId}");
        Assert.Contains("05/03/2026", details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidDate_ShowsTranslatedErrorAndKeepsWhatWasTyped()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "baixa@example.org", number: 4, joinedOn: new DateOnly(2026, 1, 10));

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/Leave/{memberId}",
            new Dictionary<string, string?>
            {
                ["LeftOn"] = "31/02/2026",
                ["LeaveReason"] = nameof(LeaveReason.Voluntary),
            });

        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Fecha no válida. Usa el formato dd/mm/aaaa", html, StringComparison.Ordinal);
        Assert.Contains("value=\"31/02/2026\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidDate_InCatalan_ShowsCatalanError()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "baixa@example.org", number: 5, joinedOn: new DateOnly(2026, 1, 10));

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/Leave/{memberId}?culture=ca",
            new Dictionary<string, string?>
            {
                ["LeftOn"] = "31/02/2026",
                ["LeaveReason"] = nameof(LeaveReason.Voluntary),
            });

        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("Data no vàlida. Fes servir el format dd/mm/aaaa", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IsoDate_StillBindsForOldLinksAndTests()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "baixa@example.org", number: 6, joinedOn: new DateOnly(2026, 1, 10));

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/Leave/{memberId}",
            new Dictionary<string, string?>
            {
                ["LeftOn"] = "2026-03-15",
                ["LeaveReason"] = nameof(LeaveReason.Voluntary),
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    // Ninguna pagina puede volver al <input type="date"> nativo: lo pinta con
    // el formato del idioma del navegador.
    [Fact]
    public void NoPage_UsesTheNativeDateInput()
    {
        var pages = Path.Combine(RepoRoot(), "src", "Asocia.Web", "Pages");
        var offenders = Directory
            .EnumerateFiles(pages, "*.cshtml", SearchOption.AllDirectories)
            .Where(file => File.ReadAllText(file).Contains("type=\"date\"", StringComparison.OrdinalIgnoreCase))
            .Select(file => Path.GetRelativePath(pages, file))
            .ToList();

        Assert.Empty(offenders);
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Asocia.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("No se encontro la raiz del repositorio (Asocia.slnx).");
    }
}
