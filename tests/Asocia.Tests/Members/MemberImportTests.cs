using System.Net;
using System.Text.RegularExpressions;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

public sealed partial class MemberImportTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static HttpClient NoRedirectClient(AsociaWebFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static async Task<string> PreviewAsync(HttpClient client, int secretaryId, string fixture, string fileName)
    {
        var bytes = MembersTestHelper.FixtureBytes(fixture);
        var response = await MembersTestHelper.PostMultipartAsync(
            client, secretaryId, "/Members/Import?handler=Preview", fileName, bytes);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MembersTestHelper.ReadHtmlAsync(response);
    }

    private static string ExtractConfirmToken(string previewHtml)
    {
        var match = ConfirmTokenRegex().Match(previewHtml);
        Assert.True(match.Success, "La vista previa no incluye el token de confirmacion.");
        return match.Groups["token"].Value;
    }

    private static async Task<(int Members, int Joined)> DbCountsAsync(AsociaWebFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return (
            await db.Members.CountAsync(),
            await db.MemberHistoryEntries.CountAsync(h => h.Kind == MemberHistoryKind.Joined));
    }

    [Fact]
    public async Task MixedCsv_PreviewsTwoErrors_AndImportsFiveValid()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", firstName: "Secretaria",
            lastName: "Junta", roles: AppRole.Secretary);

        var preview = await PreviewAsync(client, secretaryId, "import-mixto.csv", "socios.csv");
        Assert.Contains("5 filas válidas", preview, StringComparison.Ordinal);
        Assert.Contains("2 filas con errores", preview, StringComparison.Ordinal);
        Assert.Contains("Repetido en el fichero", preview, StringComparison.Ordinal);

        // Nada se ha importado todavia: solo la secretaria existe.
        Assert.Equal((1, 0), await DbCountsAsync(factory));

        var confirm = await MembersTestHelper.PostFormAsync(
            client, secretaryId, "/Members/Import?handler=Confirm",
            new Dictionary<string, string?> { ["Token"] = ExtractConfirmToken(preview) });
        var confirmHtml = await MembersTestHelper.ReadHtmlAsync(confirm);

        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        Assert.Contains("Se han importado 5 socios; 2 filas descartadas", confirmHtml, StringComparison.Ordinal);
        Assert.Equal((6, 5), await DbCountsAsync(factory));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var quoted = await db.Members.SingleAsync(m => m.MemberNumber == 103);
            Assert.Equal("Núria, Maria", quoted.FirstName);
            Assert.Equal("Ferrer \"La Vila\" Casals", quoted.LastName);
            var minimal = await db.Members.SingleAsync(m => m.MemberNumber == 102);
            Assert.Equal("soci102@example.org", minimal.Email);
        }

        var list = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members?Status=all");
        Assert.Contains("Puig Soler", list, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Windows1252Csv_ImportsWithCorrectAccents()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", firstName: "Secretaria",
            lastName: "Junta", roles: AppRole.Secretary);

        var preview = await PreviewAsync(client, secretaryId, "import-1252.csv", "socios.csv");
        Assert.Contains("2 filas válidas", preview, StringComparison.Ordinal);
        Assert.Contains("0 filas con errores", preview, StringComparison.Ordinal);
        // El fichero de prueba es del formato antiguo: las columnas que ya
        // no se guardan se ignoran y la vista previa avisa una vez.
        Assert.Contains(
            "Las columnas BirthDate, Address se ignoran", preview, StringComparison.Ordinal);

        var confirm = await MembersTestHelper.PostFormAsync(
            client, secretaryId, "/Members/Import?handler=Confirm",
            new Dictionary<string, string?> { ["Token"] = ExtractConfirmToken(preview) });
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var julia = await db.Members.SingleAsync(m => m.MemberNumber == 201);
        Assert.Equal("Júlia", julia.FirstName);
        Assert.Equal("Ferrer Casals", julia.LastName);
        var jose = await db.Members.SingleAsync(m => m.MemberNumber == 202);
        Assert.Equal("José María", jose.FirstName);
        Assert.Equal("López Ñíguez", jose.LastName);
    }

    [Fact]
    public async Task Preview_DetectsDuplicatesAgainstDatabase()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", firstName: "Secretaria",
            lastName: "Junta", roles: AppRole.Secretary);
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia101@example.org", firstName: "Otra", lastName: "Socia", number: 101);

        var preview = await PreviewAsync(client, secretaryId, "import-mixto.csv", "socios.csv");

        Assert.Contains("Ya existe en el registro", preview, StringComparison.Ordinal);
    }

    [GeneratedRegex("""name="Token"[^>]*value="(?<token>[^"]+)" """)]
    private static partial Regex ConfirmTokenRegex();
}
