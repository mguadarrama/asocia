using System.Net;
using System.Text.Json;
using Asocia.Core.Email;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Api;
using Asocia.Tests.Api.Members;
using Asocia.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Mis datos (RGPD): cada sesion ve solo lo suyo y el export no lleva datos
// de otras personas. Los datos son inventados y la hora la fija ApiFixture.
public sealed class MemberDataEndpointTests
{
    [Fact]
    public async Task Profile_ReturnsOwnDataAndNeverAnotherMembers()
    {
        using var fixture = new ApiFixture();
        var member = await MembersApi.AddMemberAsync(fixture, email: "marta@example.org");
        var other = await MembersApi.AddMemberAsync(
            fixture, AppRole.Treasurer, email: "berta@example.org");
        var now = fixture.Time.GetUtcNow().UtcDateTime;

        await UpdateAsync(fixture, db =>
        {
            var own = db.Members.Single(m => m.Id == member.Id);
            own.Phone = "600111222";
            own.Alias = "Marta P.";
            own.LastLoginAtUtc = now;

            var foreign = db.Members.Single(m => m.Id == other.Id);
            foreign.FirstName = "Berta";
            foreign.LastName = "Vidal";
        });
        await SetContactEmailAsync(fixture, "contacto@example.org");

        using var client = fixture.AuthenticatedClient(member.Id);
        var response = await client.GetAsync("/api/v1/me/profile");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        using var body = JsonDocument.Parse(raw);
        var profile = body.RootElement.GetProperty("member");

        Assert.Equal(member.Id, profile.GetProperty("id").GetInt32());
        Assert.Equal(member.MemberNumber!.Value, profile.GetProperty("memberNumber").GetInt32());
        Assert.Equal("Marta", profile.GetProperty("firstName").GetString());
        Assert.Equal("600111222", profile.GetProperty("phone").GetString());
        Assert.Equal("Marta P.", profile.GetProperty("alias").GetString());
        Assert.Equal("marta@example.org", profile.GetProperty("email").GetString());
        Assert.Empty(profile.GetProperty("roles").EnumerateArray());
        Assert.False(profile.GetProperty("isSystemAccount").GetBoolean());
        Assert.Equal(JsonValueKind.String, profile.GetProperty("joinedOn").ValueKind);
        Assert.Equal(now, profile.GetProperty("lastLoginAtUtc").GetDateTime());
        Assert.Equal(
            "contacto@example.org",
            body.RootElement.GetProperty("associationContactEmail").GetString());

        // Ni el nombre ni el email de la otra persona salen en la respuesta.
        Assert.DoesNotContain("berta@example.org", raw);
        Assert.DoesNotContain("Berta", raw);
    }

    [Fact]
    public async Task Export_ContainsOwnDataWithoutOtherPeoplesDataOrEmailBodies()
    {
        using var fixture = new ApiFixture();
        var member = await MembersApi.AddMemberAsync(fixture, email: "marta@example.org");
        var other = await MembersApi.AddMemberAsync(
            fixture, AppRole.Treasurer, email: "berta@example.org");

        await UpdateAsync(fixture, db =>
        {
            var foreign = db.Members.Single(m => m.Id == other.Id);
            foreign.FirstName = "Berta";
            foreign.LastName = "Vidal";
        });

        await AddChargeAsync(fixture, member.Id, "Cuota propia inventada", 15m, paid: 15m);
        await AddChargeAsync(fixture, other.Id, "Cuota ajena inventada", 30m, paid: 0m);
        await AddHistoryAsync(
            fixture, member.Id, byMemberId: other.Id, MemberHistoryKind.DataChanged, "Email");
        await AddHistoryAsync(
            fixture, member.Id, byMemberId: null, MemberHistoryKind.Joined, null);
        await AddOutboxAsync(fixture, member.Id, "marta@example.org", "Aviso propio");
        await AddOutboxAsync(fixture, other.Id, "berta@example.org", "Aviso ajeno");
        // Fila antigua sin MemberId: se reconoce por la direccion del socio.
        await AddOutboxAsync(fixture, null, "marta@example.org", "Aviso antiguo");

        using var client = fixture.AuthenticatedClient(member.Id);
        var response = await client.GetAsync("/api/v1/me/export");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Contains(
            "mis-datos-2027-04-01.json",
            response.Content.Headers.ContentDisposition?.ToString());

        var raw = await response.Content.ReadAsStringAsync();
        using var body = JsonDocument.Parse(raw);

        Assert.Equal(member.Id, body.RootElement.GetProperty("member").GetProperty("id").GetInt32());

        var charges = body.RootElement.GetProperty("feeCharges").EnumerateArray().ToList();
        var charge = Assert.Single(charges);
        Assert.Equal("Cuota propia inventada", charge.GetProperty("concept").GetString());
        Assert.Equal("Paid", charge.GetProperty("status").GetString());
        Assert.Equal(15m, charge.GetProperty("amount").GetDecimal());
        var payment = Assert.Single(charge.GetProperty("payments").EnumerateArray().ToList());
        Assert.Equal(15m, payment.GetProperty("amount").GetDecimal());

        var history = body.RootElement.GetProperty("history").EnumerateArray().ToList();
        Assert.Equal(2, history.Count);
        var changed = Assert.Single(
            history, h => h.GetProperty("kind").GetString() == "DataChanged");
        // De quien lo cambio solo se guardan los roles, nunca el nombre.
        Assert.Equal("Treasurer", changed.GetProperty("byRoles")[0].GetString());
        Assert.False(changed.TryGetProperty("actorName", out _));

        var subjects = body.RootElement.GetProperty("emails").EnumerateArray()
            .Select(e => e.GetProperty("subject").GetString())
            .ToList();
        Assert.Contains("Aviso propio", subjects);
        Assert.Contains("Aviso antiguo", subjects);
        Assert.DoesNotContain("Aviso ajeno", subjects);
        Assert.All(
            body.RootElement.GetProperty("emails").EnumerateArray(),
            e => Assert.False(e.TryGetProperty("htmlBody", out _)));

        // Nada de la otra persona ni el cuerpo de los emails.
        Assert.DoesNotContain("Cuota ajena inventada", raw);
        Assert.DoesNotContain("Aviso ajeno", raw);
        Assert.DoesNotContain("berta@example.org", raw);
        Assert.DoesNotContain("Berta", raw);
        Assert.DoesNotContain("cuerpo-privado-inventado", raw);
    }

    [Fact]
    public async Task SystemAccount_HasProfileAndExportWithoutMemberNumber()
    {
        using var fixture = new ApiFixture();
        var account = await MembersApi.AddMemberAsync(
            fixture, AppRole.Admin, email: "admin@example.org", systemAccount: true);
        await UpdateAsync(fixture, db =>
        {
            // Una cuenta tecnica no ocupa numero de socio.
            db.Members.Single(m => m.Id == account.Id).MemberNumber = null;
        });

        using var client = fixture.AuthenticatedClient(account.Id);

        var profileResponse = await client.GetAsync("/api/v1/me/profile");
        Assert.Equal(HttpStatusCode.OK, profileResponse.StatusCode);
        using var profile = JsonDocument.Parse(
            await profileResponse.Content.ReadAsStringAsync());
        var card = profile.RootElement.GetProperty("member");
        Assert.Equal(JsonValueKind.Null, card.GetProperty("memberNumber").ValueKind);
        Assert.True(card.GetProperty("isSystemAccount").GetBoolean());
        Assert.Equal("Admin", card.GetProperty("roles")[0].GetString());

        var exportResponse = await client.GetAsync("/api/v1/me/export");
        Assert.Equal(HttpStatusCode.OK, exportResponse.StatusCode);
        using var export = JsonDocument.Parse(await exportResponse.Content.ReadAsStringAsync());
        Assert.Empty(export.RootElement.GetProperty("feeCharges").EnumerateArray());
    }

    [Fact]
    public async Task WithoutSession_ProfileAndExportReturn401()
    {
        using var fixture = new ApiFixture();

        foreach (var url in new[] { "/api/v1/me/profile", "/api/v1/me/export" })
        {
            var response = await fixture.Client.GetAsync(url);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            using var problem = await ApiFixture.ReadProblemAsync(response);
            Assert.Equal("auth.required", problem.RootElement.GetProperty("code").GetString());
        }
    }

    private static async Task UpdateAsync(ApiFixture fixture, Action<AsociaDbContext> change)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        change(db);
        await db.SaveChangesAsync();
    }

    // Se guarda con el servicio (no a mano en la base) para que invalide la
    // cache del proveedor de ajustes que lee el endpoint.
    private static async Task SetContactEmailAsync(ApiFixture fixture, string email)
    {
        using var scope = fixture.Services.CreateScope();
        var settings = scope.ServiceProvider.GetRequiredService<IAssociationSettingsService>();
        var current = await settings.GetAsync();
        await settings.SaveAsync(new AssociationSettingsUpdateCommand(
            current.Name,
            current.ShortName,
            current.TaxId,
            email,
            current.DefaultCulture,
            current.TimeZoneId,
            current.AnonymizeAfterYears,
            null));
    }

    private static async Task<int> AddChargeAsync(
        ApiFixture fixture, int memberId, string concept, decimal amount, decimal paid)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var type = TestData.FeeType(name: "Cuota de prueba");
        db.FeeTypes.Add(type);
        await db.SaveChangesAsync();

        var charge = TestData.FeeCharge(memberId, type.Id, amount);
        charge.Concept = concept;
        db.FeeCharges.Add(charge);
        await db.SaveChangesAsync();

        if (paid > 0)
        {
            db.FeePayments.Add(TestData.FeePayment(charge.Id, paid));
            await db.SaveChangesAsync();
        }

        return charge.Id;
    }

    private static async Task AddHistoryAsync(
        ApiFixture fixture,
        int memberId,
        int? byMemberId,
        MemberHistoryKind kind,
        string? details)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        db.MemberHistoryEntries.Add(new MemberHistoryEntry
        {
            MemberId = memberId,
            ByMemberId = byMemberId,
            OccurredAtUtc = fixture.Time.GetUtcNow().UtcDateTime,
            Kind = kind,
            Details = details,
        });
        await db.SaveChangesAsync();
    }

    private static async Task AddOutboxAsync(
        ApiFixture fixture, int? memberId, string toAddress, string subject)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var now = fixture.Time.GetUtcNow().UtcDateTime;
        db.OutboxMessages.Add(new OutboxMessage
        {
            MemberId = memberId,
            ToAddress = toAddress,
            Subject = subject,
            HtmlBody = "<p>cuerpo-privado-inventado</p>",
            TextBody = "cuerpo-privado-inventado",
            Priority = EmailPriority.Normal,
            Status = OutboxStatus.Sent,
            NotBeforeUtc = now,
            CreatedAtUtc = now,
            SentAtUtc = now,
            Category = "notice",
        });
        await db.SaveChangesAsync();
    }
}
