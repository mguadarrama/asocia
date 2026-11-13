using System.Net;
using System.Text;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Importación y exportación de las columnas opcionales Alias y Notes:
// datos inventados en todos los casos.
public sealed class MemberCsvAliasNotesTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    [Fact]
    public async Task PreviewImport_WithAliasAndNotes_SavesBothOnCommit()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        const string content =
            "MemberNumber;FirstName;LastName;Email;Phone;NationalId;BirthDate;Address;JoinedOn;Alias;Notes\n"
            + "311;Marta;Puig Soler;socia311@example.org;;;;;10/01/2027;La Marta;Viu a la casa del costat\n"
            + "312;Jordi;Vila Roca;soci312@example.org;;;;;10/01/2027;;\n";

        var preview = await registry.PreviewImportAsync(content);
        Assert.Equal(2, preview.ValidRows.Count);
        Assert.Empty(preview.ErrorRows);
        Assert.Equal("La Marta", preview.ValidRows[0].Alias);
        Assert.Equal("Viu a la casa del costat", preview.ValidRows[0].Notes);
        Assert.Null(preview.ValidRows[1].Alias);
        Assert.Null(preview.ValidRows[1].Notes);

        await registry.CommitImportAsync(preview);

        Assert.Equal("La Marta", (await db.Members.SingleAsync(m => m.MemberNumber == 311)).Alias);
        Assert.Equal("Viu a la casa del costat", (await db.Members.SingleAsync(m => m.MemberNumber == 311)).Notes);
        Assert.Null((await db.Members.SingleAsync(m => m.MemberNumber == 312)).Alias);
        Assert.Null((await db.Members.SingleAsync(m => m.MemberNumber == 312)).Notes);
    }

    [Fact]
    public async Task PreviewImport_WithoutAliasAndNotesColumns_StillWorks()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        const string content =
            "MemberNumber;FirstName;LastName;Email;Phone;NationalId;BirthDate;Address;JoinedOn\n"
            + "313;Anna;Roig Gil;socia313@example.org;;;;;10/01/2027\n";

        var preview = await registry.PreviewImportAsync(content);
        Assert.Single(preview.ValidRows);
        Assert.Empty(preview.ErrorRows);

        await registry.CommitImportAsync(preview);

        var saved = await db.Members.SingleAsync(m => m.MemberNumber == 313);
        Assert.Null(saved.Alias);
        Assert.Null(saved.Notes);
    }

    [Fact]
    public async Task PreviewImport_AliasTooLong_IsRowError()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();

        var content =
            "MemberNumber;FirstName;LastName;Email;Phone;NationalId;BirthDate;Address;JoinedOn;Alias\n"
            + $"314;Jordi;Vila Roca;soci314@example.org;;;;;10/01/2027;{new string('a', 101)}\n";

        var preview = await registry.PreviewImportAsync(content);
        Assert.Empty(preview.ValidRows);
        Assert.Single(preview.ErrorRows);
        Assert.Contains(
            preview.ErrorRows[0].Violations,
            v => v.Field == nameof(Member.Alias) && v.Code == MemberRuleCode.TooLong);
    }

    [Fact]
    public async Task ExportAndImport_RoundTripsNotes()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var member = new Member
        {
            MemberNumber = 315,
            FirstName = "Núria",
            LastName = "Ferrer Casals",
            Email = "socia315@example.org",
            JoinedOn = new DateOnly(2027, 1, 10),
            Alias = "La Núria",
            Notes = "Avisa per correu abans de passar la quota",
        };
        var text = MemberCsvParser.Decode(MemberCsvExporter.Export([member]));
        Assert.Contains("Notes", text, StringComparison.Ordinal);

        var preview = await registry.PreviewImportAsync(text);
        Assert.Single(preview.ValidRows);
        Assert.Empty(preview.ErrorRows);
        await registry.CommitImportAsync(preview);

        var saved = await db.Members.SingleAsync(m => m.MemberNumber == 315);
        Assert.Equal("Avisa per correu abans de passar la quota", saved.Notes);
        Assert.Equal("La Núria", saved.Alias);
    }

    [Fact]
    public void Export_ProtectsNotesStartingWithEquals()
    {
        var member = new Member
        {
            MemberNumber = 316,
            FirstName = "Pau",
            LastName = "Vidal Rius",
            Email = "soci316@example.org",
            JoinedOn = new DateOnly(2027, 1, 10),
            Notes = "=SUMA(A1:A2)",
        };
        var text = Encoding.UTF8.GetString(MemberCsvExporter.Export([member]));

        Assert.Contains("Notes", text, StringComparison.Ordinal);
        Assert.Contains("'=SUMA(A1:A2)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PreviewPage_ShowsAliasNextToName()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var secretaryId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", firstName: "Secretaria",
            lastName: "Junta", roles: AppRole.Secretary);

        const string content =
            "MemberNumber;FirstName;LastName;Email;Phone;NationalId;BirthDate;Address;JoinedOn;Alias\n"
            + "317;Marta;Puig Soler;socia317@example.org;;;;;10/01/2027;La Marta\n";
        var response = await MembersTestHelper.PostMultipartAsync(
            client, secretaryId, "/Members/Import?handler=Preview", "socios.csv",
            Encoding.UTF8.GetBytes(content));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await MembersTestHelper.ReadHtmlAsync(response);

        Assert.Contains("La Marta", html, StringComparison.Ordinal);
    }
}
