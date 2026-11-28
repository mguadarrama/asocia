using System.Net;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Asocia.Web.Pages.Settings;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Tarea 060: sin la marca de petición del exsocio (derecho de supresión), la
// anonimización solo se permite cuando ya ha pasado el plazo de conservación
// configurado, con la misma regla que PrivacyCandidates. Datos inventados.
public sealed class MemberAnonymizationRetentionTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static HttpClient NoRedirectClient(AsociaWebFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private sealed record Seed(int MemberId, int AdminId);

    // Exsocio dado de baja hace diez días, con un plazo de conservación de
    // cinco años de fondo.
    private static async Task<Seed> SeedAsync(AsociaWebFactory factory, int? retentionYears = 5)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        var admin = TestData.Member(email: "admin.retention@example.org", firstName: "Ada", lastName: "Ministra");
        admin.MemberNumber = 700;
        var member = TestData.Member(
            email: "baixa.retention@example.org", firstName: "Jordi", lastName: "Vila Roca",
            joinedOn: today.AddYears(-10));
        member.MemberNumber = 701;
        member.LeftOn = today.AddDays(-10);
        member.LeaveReason = LeaveReason.Voluntary;
        db.Members.AddRange(admin, member);
        await db.SaveChangesAsync();
        db.MemberRoles.Add(TestData.Role(admin.Id, AppRole.Admin));
        await db.SaveChangesAsync();

        var settings = await db.AssociationSettings.FindAsync(1);
        if (settings is null)
        {
            settings = new AssociationSettings { Id = 1, Name = "Asocia" };
            db.AssociationSettings.Add(settings);
        }

        settings.AnonymizeAfterYears = retentionYears;
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<IAssociationSettingsProvider>().Invalidate();

        return new Seed(member.Id, admin.Id);
    }

    // Socio antiguo: la baja pasó el plazo configurado.
    private static async Task<Seed> SeedElapsedAsync(AsociaWebFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var member = await db.Members.SingleAsync(m => m.LastName == "Vila Roca");
        member.LeftOn = today.AddYears(-6);
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<IAssociationSettingsProvider>().Invalidate();
        return new Seed(member.Id, (await db.Members.SingleAsync(m => m.MemberNumber == 700)).Id);
    }

    private static async Task<MemberAnonymizationException> AnonymizeExpectingErrorAsync(
        AsociaWebFactory factory, int memberId, int adminId)
    {
        using var scope = factory.Services.CreateScope();
        var anonymizer = scope.ServiceProvider.GetRequiredService<IMemberAnonymizer>();
        return await Assert.ThrowsAsync<MemberAnonymizationException>(
            () => anonymizer.AnonymizeAsync(memberId, adminId));
    }

    // La regla del servicio y la lista de candidatos de Privacidad no pueden
    // separarse: si una cambia, este test lo dice.
    [Fact]
    public async Task RetentionRule_MatchesPrivacyCandidates()
    {
        using var factory = CreateFactory();
        var seed = await SeedAsync(factory, retentionYears: 2);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var cutoff = MemberRetention.Cutoff(today, 2);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var exactlyOnCutoff = TestData.Member(email: "cutoff@example.org", firstName: "Just", lastName: "Avui");
            exactlyOnCutoff.LeftOn = cutoff;
            exactlyOnCutoff.LeaveReason = LeaveReason.Voluntary;
            var beforeCutoff = TestData.Member(email: "abans@example.org", firstName: "Abans", lastName: "Ahir");
            beforeCutoff.LeftOn = cutoff.AddDays(-1);
            beforeCutoff.LeaveReason = LeaveReason.Voluntary;
            db.Members.AddRange(exactlyOnCutoff, beforeCutoff);
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var candidates = await PrivacyCandidates.LoadAsync(db, 2, today);
            var expected = await db.Members
                .Where(m => m.Id == seed.MemberId || m.Email == "cutoff@example.org" || m.Email == "abans@example.org")
                .ToListAsync();
            Assert.Equal(
                expected.Where(m => MemberRetention.HasElapsed(m.LeftOn, today, 2))
                    .Select(m => m.Id)
                    .OrderBy(id => id),
                candidates.Select(m => m.Id).OrderBy(id => id));
            Assert.Single(candidates, m => m.Email == "abans@example.org");
            Assert.DoesNotContain(candidates, m => m.Email == "cutoff@example.org");
        }
    }

    [Fact]
    public async Task Anonymize_BeforeRetention_WithoutMemberRequest_IsRejected()
    {
        using var factory = CreateFactory();
        var seed = await SeedAsync(factory);

        var error = await AnonymizeExpectingErrorAsync(factory, seed.MemberId, seed.AdminId);

        Assert.Equal(MemberAnonymizationError.RetentionNotElapsed, error.Error);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = await db.Members.SingleAsync(m => m.Id == seed.MemberId);
        Assert.Null(member.AnonymizedAtUtc);
        Assert.Equal("Jordi", member.FirstName);
    }

    // Si el plazo no está configurado, PrivacyCandidates no propone a nadie:
    // tampoco se puede anonimizar sin la marca de petición.
    [Fact]
    public async Task Anonymize_WithoutRetentionConfigured_WithoutMemberRequest_IsRejected()
    {
        using var factory = CreateFactory();
        var seed = await SeedAsync(factory, retentionYears: null);

        var error = await AnonymizeExpectingErrorAsync(factory, seed.MemberId, seed.AdminId);

        Assert.Equal(MemberAnonymizationError.RetentionNotElapsed, error.Error);
    }

    // El plazo ya pasó: no hace falta la marca.
    [Fact]
    public async Task Anonymize_AfterRetention_WithoutMemberRequest_Succeeds()
    {
        using var factory = CreateFactory();
        var seed = await SeedAsync(factory);
        seed = await SeedElapsedAsync(factory);

        using var scope = factory.Services.CreateScope();
        var anonymizer = scope.ServiceProvider.GetRequiredService<IMemberAnonymizer>();
        await anonymizer.AnonymizeAsync(seed.MemberId, seed.AdminId);

        using var check = factory.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = await db.Members.SingleAsync(m => m.Id == seed.MemberId);
        Assert.NotNull(member.AnonymizedAtUtc);
        Assert.Equal("Exsocio nº 701", member.FullName);
        var entry = await db.MemberHistoryEntries.SingleAsync(h => h.MemberId == seed.MemberId);
        Assert.Equal(MemberHistoryKind.Anonymized, entry.Kind);
    }

    // Con la marca de petición sí se puede adelantar, y el historial lo
    // anota sin datos personales.
    [Fact]
    public async Task Anonymize_BeforeRetention_AtMemberRequest_Succeeds_AndHistorySaysRequested()
    {
        using var factory = CreateFactory();
        var seed = await SeedAsync(factory);

        using (var scope = factory.Services.CreateScope())
        {
            var anonymizer = scope.ServiceProvider.GetRequiredService<IMemberAnonymizer>();
            await anonymizer.AnonymizeAsync(seed.MemberId, seed.AdminId, atMemberRequest: true);
        }

        using var check = factory.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = await db.Members.SingleAsync(m => m.Id == seed.MemberId);
        Assert.NotNull(member.AnonymizedAtUtc);
        Assert.Equal("Exsocio nº 701", member.FullName);
        Assert.Null(member.Alias);
        var entry = await db.MemberHistoryEntries
            .SingleAsync(h => h.MemberId == seed.MemberId);
        Assert.Equal(MemberHistoryKind.AnonymizedAtRequest, entry.Kind);
        Assert.Null(entry.Details);
        Assert.Equal(seed.AdminId, entry.ByMemberId);
    }

    // La ficha avisa y no deja anonimizar sin la marca: el POST se puede
    // manipular, así que el servicio también lo rechaza.
    [Fact]
    public async Task Page_BeforeRetention_WithoutTheRequestMark_DoesNotAnonymize()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var seed = await SeedAsync(factory);

        var form = await MembersTestHelper.GetStringAsync(
            client, seed.AdminId, $"/Members/Details/{seed.MemberId}");
        Assert.Contains("no ha pasado el plazo de conservación", form, StringComparison.Ordinal);
        Assert.Contains("id=\"anonymize-request\"", form, StringComparison.Ordinal);
        // El botón no se activa hasta marcar la petición.
        Assert.Contains("id=\"anonymize-submit\"", form, StringComparison.Ordinal);
        Assert.Contains("disabled=\"disabled\"", form, StringComparison.Ordinal);

        var response = await MembersTestHelper.PostFormAsync(
            client, seed.AdminId, $"/Members/Details/{seed.MemberId}?handler=Anonymize",
            new Dictionary<string, string?> { ["confirmation"] = "701" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("no ha pasado el plazo de conservación", html, StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Null((await db.Members.SingleAsync(m => m.Id == seed.MemberId)).AnonymizedAtUtc);
    }

    // La lista de Privacidad solo enseña candidatos pasada la retención, pero
    // el POST se puede manipular con otro id: el servicio lo rechaza igual.
    [Fact]
    public async Task PrivacyPage_ManipulatedIdBeforeRetention_DoesNotAnonymize()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var seed = await SeedAsync(factory);

        var response = await SettingsHttpPostAsync(
            client, seed.AdminId,
            $"/Settings/Privacy?handler=Anonymize&id={seed.MemberId}",
            new Dictionary<string, string?> { ["confirmation"] = "701" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Null((await db.Members.SingleAsync(m => m.Id == seed.MemberId)).AnonymizedAtUtc);
    }

    private static async Task<HttpResponseMessage> SettingsHttpPostAsync(
        HttpClient client, int memberId, string url, Dictionary<string, string?> fields)
    {
        var html = await MembersTestHelper.GetStringAsync(client, memberId, "/Settings/Privacy");
        var token = MembersTestHelper.ExtractAntiforgeryToken(html);
        fields["__RequestVerificationToken"] = token;
        using var content = new FormUrlEncodedContent(fields!);
        var post = MembersTestHelper.Authed(HttpMethod.Post, url, memberId);
        post.Content = content;
        return await client.SendAsync(post);
    }

    // Con la marca, la ficha anonimiza igual que cuando el plazo ya pasó.
    [Fact]
    public async Task Page_BeforeRetention_WithTheRequestMark_Anonymizes()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var seed = await SeedAsync(factory);

        var response = await MembersTestHelper.PostFormAsync(
            client, seed.AdminId, $"/Members/Details/{seed.MemberId}?handler=Anonymize",
            new Dictionary<string, string?>
            {
                ["confirmation"] = "701",
                ["atMemberRequest"] = "true",
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var html = await MembersTestHelper.GetStringAsync(
            client, seed.AdminId, $"/Members/Details/{seed.MemberId}");
        Assert.Contains("Exsocio nº 701", html, StringComparison.Ordinal);
        Assert.Contains("a petición del exsocio", html, StringComparison.Ordinal);
    }
}

