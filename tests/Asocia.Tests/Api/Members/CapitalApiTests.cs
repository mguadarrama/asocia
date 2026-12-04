using System.Net;
using System.Text.Json;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api.Members;

// Capital social (cooperativas): permisos por rol, saldo que nunca queda
// negativo, historial, capital.disabled, listado general, Mis datos y CSV.
// Todo con datos inventados y la hora que fija ApiFixture.
public sealed class CapitalApiTests
{
    private static async Task SetCooperativeAsync(ApiFixture fixture)
    {
        using var scope = fixture.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAssociationSettingsService>();
        var current = await service.GetAsync();
        await service.SaveAsync(
            new AssociationSettingsUpdateCommand(
                current.Name,
                current.ShortName,
                current.TaxId,
                current.ContactEmail,
                current.DefaultCulture,
                current.TimeZoneId,
                current.AnonymizeAfterYears,
                Logo: null,
                EntityKind: EntityKind.Cooperative));
    }

    private static object Entry(string date = "2026-03-01", decimal amount = 100m, string? concept = null) =>
        new { entryDate = date, amount, concept };

    private static async Task<int> AddEntryAsync(
        HttpClient client, string csrf, int memberId, decimal amount, string date = "2026-03-01")
    {
        var response = await MembersApi.PostJsonAsync(
            client, $"/api/v1/members/{memberId}/capital", Entry(date, amount), csrf);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(response);
        return body.RootElement.GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task Association_ReturnsCapitalDisabledNeverAServerError()
    {
        using var fixture = new ApiFixture();
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, treasurer.Id);

        var overview = await client.GetAsync("/api/v1/capital");
        var member = await client.GetAsync($"/api/v1/members/{treasurer.Id}/capital");
        var add = await MembersApi.PostJsonAsync(
            client, $"/api/v1/members/{treasurer.Id}/capital", Entry(), csrf);

        foreach (var response in new[] { overview, member, add })
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("capital.disabled", await MembersApi.ReadCodeAsync(response));
        }

        // La lista de socios dice que el capital no esta activo: React no
        // pide el listado general ni pinta la columna.
        using var list = await MembersApi.ReadJsonAsync(
            await client.GetAsync("/api/v1/members"));
        Assert.False(list.RootElement.GetProperty("capitalEnabled").GetBoolean());
    }

    [Theory]
    [InlineData(AppRole.Treasurer)]
    [InlineData(AppRole.Secretary)]
    [InlineData(AppRole.President)]
    [InlineData(AppRole.Admin)]
    public async Task Board_ReadsAnyMembersCapital(AppRole role)
    {
        using var fixture = new ApiFixture();
        await SetCooperativeAsync(fixture);
        var target = await MembersApi.AddMemberAsync(fixture);
        var reader = await MembersApi.AddMemberAsync(fixture, role);
        using var client = fixture.AuthenticatedClient(reader.Id);

        var response = await client.GetAsync($"/api/v1/members/{target.Id}/capital");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // La ficha dice que el capital esta activo para que React enseñe el
        // bloque; la lista, para que enseñe la columna.
        using var details = await MembersApi.ReadJsonAsync(
            await client.GetAsync($"/api/v1/members/{target.Id}"));
        Assert.True(details.RootElement.GetProperty("capitalEnabled").GetBoolean());

        using var list = await MembersApi.ReadJsonAsync(
            await client.GetAsync("/api/v1/members"));
        Assert.True(list.RootElement.GetProperty("capitalEnabled").GetBoolean());
    }

    [Fact]
    public async Task Member_ReadsOwnCapitalButNotAnothers()
    {
        using var fixture = new ApiFixture();
        await SetCooperativeAsync(fixture);
        var member = await MembersApi.AddMemberAsync(fixture);
        var other = await MembersApi.AddMemberAsync(fixture);
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        var (treasurerClient, csrf) = await MembersApi.SignedInAsync(fixture, treasurer.Id);
        await AddEntryAsync(treasurerClient, csrf, member.Id, 250m);

        using var client = fixture.AuthenticatedClient(member.Id);
        var own = await client.GetAsync($"/api/v1/members/{member.Id}/capital");
        var foreign = await client.GetAsync($"/api/v1/members/{other.Id}/capital");
        var overview = await client.GetAsync("/api/v1/capital");

        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);
        Assert.Equal("auth.forbidden", await MembersApi.ReadCodeAsync(foreign));
        Assert.Equal(HttpStatusCode.Forbidden, overview.StatusCode);
    }

    [Theory]
    [InlineData(AppRole.Treasurer, true)]
    [InlineData(AppRole.Admin, true)]
    [InlineData(AppRole.Secretary, false)]
    [InlineData(AppRole.President, false)]
    [InlineData(null, false)]
    public async Task OnlyTreasury_CanAddCorrectAndDelete(AppRole? role, bool allowed)
    {
        using var fixture = new ApiFixture();
        await SetCooperativeAsync(fixture);
        var target = await MembersApi.AddMemberAsync(fixture);
        var actor = await MembersApi.AddMemberAsync(fixture, role);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, actor.Id);

        var add = await MembersApi.PostJsonAsync(
            client, $"/api/v1/members/{target.Id}/capital", Entry(), csrf);

        Assert.Equal(
            allowed ? HttpStatusCode.Created : HttpStatusCode.Forbidden, add.StatusCode);
        if (!allowed)
        {
            Assert.Equal("auth.forbidden", await MembersApi.ReadCodeAsync(add));
            return;
        }

        using var body = await MembersApi.ReadJsonAsync(add);
        var id = body.RootElement.GetProperty("id").GetInt32();

        var update = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{target.Id}/capital/{id}",
            Entry(amount: 120m),
            csrf);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var delete = await MembersApi.SendJsonAsync(
            client,
            HttpMethod.Delete,
            $"/api/v1/members/{target.Id}/capital/{id}",
            null,
            csrf);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
    }

    [Fact]
    public async Task NegativeBalance_IsRejectedByAddCorrectAndDelete()
    {
        using var fixture = new ApiFixture();
        await SetCooperativeAsync(fixture);
        var member = await MembersApi.AddMemberAsync(fixture);
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, treasurer.Id);

        var contributionId = await AddEntryAsync(client, csrf, member.Id, 100m);
        var refundId = await AddEntryAsync(client, csrf, member.Id, -40m);

        // Una devolucion mayor que el saldo no se apunta.
        var tooMuch = await MembersApi.PostJsonAsync(
            client, $"/api/v1/members/{member.Id}/capital", Entry(amount: -100m), csrf);
        Assert.Equal(HttpStatusCode.Conflict, tooMuch.StatusCode);
        Assert.Equal("capital.negative_balance", await MembersApi.ReadCodeAsync(tooMuch));

        // Tampoco una correccion que deje el saldo en negativo.
        var correction = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{member.Id}/capital/{contributionId}",
            Entry(amount: 10m),
            csrf);
        Assert.Equal(HttpStatusCode.Conflict, correction.StatusCode);
        Assert.Equal("capital.negative_balance", await MembersApi.ReadCodeAsync(correction));

        // Borrar la aportacion dejaria la devolucion sola (-40).
        var delete = await MembersApi.SendJsonAsync(
            client,
            HttpMethod.Delete,
            $"/api/v1/members/{member.Id}/capital/{contributionId}",
            null,
            csrf);
        Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
        Assert.Equal("capital.negative_balance", await MembersApi.ReadCodeAsync(delete));

        // Nada se ha escrito: el saldo sigue siendo 60 y hay dos movimientos.
        var capital = await client.GetAsync($"/api/v1/members/{member.Id}/capital");
        using var body = await MembersApi.ReadJsonAsync(capital);
        Assert.Equal(60m, body.RootElement.GetProperty("balance").GetDecimal());
        Assert.Equal(2, body.RootElement.GetProperty("entries").GetArrayLength());

        // La devolucion de 40 si se puede borrar (el saldo queda en 100).
        var deleteRefund = await MembersApi.SendJsonAsync(
            client,
            HttpMethod.Delete,
            $"/api/v1/members/{member.Id}/capital/{refundId}",
            null,
            csrf);
        Assert.Equal(HttpStatusCode.NoContent, deleteRefund.StatusCode);
    }

    [Fact]
    public async Task Movements_LeaveTraceInTheMemberHistory()
    {
        using var fixture = new ApiFixture();
        await SetCooperativeAsync(fixture);
        var member = await MembersApi.AddMemberAsync(fixture);
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, treasurer.Id);

        var id = await AddEntryAsync(client, csrf, member.Id, 90m);
        var update = await MembersApi.PutJsonAsync(
            client, $"/api/v1/members/{member.Id}/capital/{id}", Entry(amount: 95m), csrf);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var delete = await MembersApi.SendJsonAsync(
            client,
            HttpMethod.Delete,
            $"/api/v1/members/{member.Id}/capital/{id}",
            null,
            csrf);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var history = await db.MemberHistoryEntries
            .AsNoTracking()
            .Where(h => h.MemberId == member.Id)
            .OrderBy(h => h.Id)
            .ToListAsync();

        Assert.Equal(
            [
                MemberHistoryKind.CapitalAdded,
                MemberHistoryKind.CapitalUpdated,
                MemberHistoryKind.CapitalRemoved,
            ],
            history.Select(h => h.Kind));
        Assert.All(history, h => Assert.Equal(treasurer.Id, h.ByMemberId));
        Assert.All(history, h => Assert.Contains("2026-03-01", h.Details));
    }

    [Fact]
    public async Task Overview_ReturnsTotalPerMemberAndEntityTotal()
    {
        using var fixture = new ApiFixture();
        await SetCooperativeAsync(fixture);
        var first = await MembersApi.AddMemberAsync(fixture);
        var second = await MembersApi.AddMemberAsync(fixture);
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, treasurer.Id);

        await AddEntryAsync(client, csrf, first.Id, 300m);
        await AddEntryAsync(client, csrf, second.Id, 200m);
        await AddEntryAsync(client, csrf, second.Id, -50m);

        using var body = await MembersApi.ReadJsonAsync(
            await client.GetAsync("/api/v1/capital"));
        var items = body.RootElement.GetProperty("items").EnumerateArray().ToList();

        Assert.Equal(2, items.Count);
        Assert.Equal(300m, items.Single(i => i.GetProperty("memberId").GetInt32() == first.Id)
            .GetProperty("balance").GetDecimal());
        Assert.Equal(150m, items.Single(i => i.GetProperty("memberId").GetInt32() == second.Id)
            .GetProperty("balance").GetDecimal());
        Assert.Equal(450m, body.RootElement.GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task ProfileAndExport_IncludeOwnCapital()
    {
        using var fixture = new ApiFixture();
        await SetCooperativeAsync(fixture);
        var member = await MembersApi.AddMemberAsync(fixture);
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        var (treasurerClient, csrf) = await MembersApi.SignedInAsync(fixture, treasurer.Id);
        await AddEntryAsync(treasurerClient, csrf, member.Id, 400m, "2026-02-01");

        using var client = fixture.AuthenticatedClient(member.Id);
        using var profile = await MembersApi.ReadJsonAsync(
            await client.GetAsync("/api/v1/me/profile"));
        var capital = profile.RootElement
            .GetProperty("member")
            .GetProperty("capital");

        Assert.Equal(400m, capital.GetProperty("balance").GetDecimal());
        Assert.Equal(1, capital.GetProperty("entries").GetArrayLength());

        using var export = await MembersApi.ReadJsonAsync(
            await client.GetAsync("/api/v1/me/export"));
        Assert.Equal(
            400m,
            export.RootElement
                .GetProperty("member")
                .GetProperty("capital")
                .GetProperty("balance")
                .GetDecimal());
    }

    [Fact]
    public async Task Profile_WithoutCooperative_HasNoCapital()
    {
        using var fixture = new ApiFixture();
        var member = await MembersApi.AddMemberAsync(fixture);
        using var client = fixture.AuthenticatedClient(member.Id);

        using var body = await MembersApi.ReadJsonAsync(
            await client.GetAsync("/api/v1/me/profile"));

        Assert.Equal(
            JsonValueKind.Null,
            body.RootElement.GetProperty("member").GetProperty("capital").ValueKind);
    }

    [Fact]
    public async Task Csv_AddsTheCapitalColumnOnlyInACooperative()
    {
        using var fixture = new ApiFixture();
        var member = await MembersApi.AddMemberAsync(fixture);
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);

        var before = await (await client.GetAsync("/api/v1/members/export"))
            .Content.ReadAsStringAsync();
        Assert.DoesNotContain("Capital", before);

        await SetCooperativeAsync(fixture);
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        var (treasurerClient, treasurerCsrf) = await MembersApi.SignedInAsync(
            fixture, treasurer.Id);
        await AddEntryAsync(treasurerClient, treasurerCsrf, member.Id, 125.5m);

        var after = await (await client.GetAsync("/api/v1/members/export"))
            .Content.ReadAsStringAsync();
        var header = after.Split('\n')[0].Trim();
        Assert.Contains("Capital", header);
        Assert.Contains("125.50", after);
    }

    [Fact]
    public async Task Entry_WithZeroAmountOrTooManyDecimals_ReturnsFieldErrors()
    {
        using var fixture = new ApiFixture();
        await SetCooperativeAsync(fixture);
        var member = await MembersApi.AddMemberAsync(fixture);
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, treasurer.Id);

        var zero = await MembersApi.PostJsonAsync(
            client, $"/api/v1/members/{member.Id}/capital", Entry(amount: 0m), csrf);
        Assert.Equal(HttpStatusCode.BadRequest, zero.StatusCode);
        using (var problem = await ApiFixture.ReadProblemAsync(zero))
        {
            Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
            Assert.Equal(
                "not_zero",
                problem.RootElement
                    .GetProperty("errors")
                    .GetProperty("amount")[0]
                    .GetString());
        }

        var decimals = await MembersApi.PostJsonAsync(
            client, $"/api/v1/members/{member.Id}/capital", Entry(amount: 10.125m), csrf);
        Assert.Equal(HttpStatusCode.BadRequest, decimals.StatusCode);
        using (var problem = await ApiFixture.ReadProblemAsync(decimals))
        {
            Assert.Equal(
                "too_many_decimals",
                problem.RootElement
                    .GetProperty("errors")
                    .GetProperty("amount")[0]
                    .GetString());
        }

        var noDate = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{member.Id}/capital",
            new { amount = 10m, concept = (string?)null },
            csrf);
        Assert.Equal(HttpStatusCode.BadRequest, noDate.StatusCode);
        using (var problem = await ApiFixture.ReadProblemAsync(noDate))
        {
            Assert.Equal(
                "required",
                problem.RootElement
                    .GetProperty("errors")
                    .GetProperty("entryDate")[0]
                    .GetString());
        }
    }

    [Fact]
    public async Task UnknownMemberOrEntry_ReturnsNotFound()
    {
        using var fixture = new ApiFixture();
        await SetCooperativeAsync(fixture);
        var member = await MembersApi.AddMemberAsync(fixture);
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, treasurer.Id);

        var unknownMember = await client.GetAsync("/api/v1/members/999999/capital");
        Assert.Equal(HttpStatusCode.NotFound, unknownMember.StatusCode);
        Assert.Equal("members.not_found", await MembersApi.ReadCodeAsync(unknownMember));

        var unknownEntry = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{member.Id}/capital/999999",
            Entry(),
            csrf);
        Assert.Equal(HttpStatusCode.NotFound, unknownEntry.StatusCode);
        Assert.Equal("capital.not_found", await MembersApi.ReadCodeAsync(unknownEntry));
    }
}
