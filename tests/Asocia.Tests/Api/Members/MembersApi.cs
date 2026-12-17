using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api.Members;

// Ayudas locales de los tests de la API de socios. ApiFixture y Support son
// contratos compartidos: no se tocan. Cada cliente nuevo pide su propio
// token antiforgery despues de fijar la identidad, porque el token va ligado
// al usuario autenticado.
internal static class MembersApi
{
    private const string CsrfHeader = "X-XSRF-TOKEN";

    private static int _emailSequence;

    internal static string Email(string prefix = "socia") =>
        $"{prefix}{Interlocked.Increment(ref _emailSequence)}@example.org";

    internal static async Task<(HttpClient Client, string Csrf)> SignedInAsync(
        ApiFixture fixture, int memberId)
    {
        var client = fixture.AuthenticatedClient(memberId);
        return (client, await GetCsrfAsync(client));
    }

    internal static async Task<string> GetCsrfAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/auth/csrf");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("token").GetString() ?? "";
    }

    internal static async Task<HttpResponseMessage> SendJsonAsync(
        HttpClient client, HttpMethod method, string url, object? body, string? csrf)
    {
        var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (csrf is not null)
        {
            request.Headers.Add(CsrfHeader, csrf);
        }

        return await client.SendAsync(request);
    }

    internal static Task<HttpResponseMessage> PostJsonAsync(
        HttpClient client, string url, object? body, string? csrf) =>
        SendJsonAsync(client, HttpMethod.Post, url, body, csrf);

    internal static Task<HttpResponseMessage> PutJsonAsync(
        HttpClient client, string url, object? body, string? csrf) =>
        SendJsonAsync(client, HttpMethod.Put, url, body, csrf);

    internal static async Task<HttpResponseMessage> PostFileAsync(
        HttpClient client, string url, byte[] bytes, string fileName, string csrf)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(file, "file", fileName);

        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
        request.Headers.Add(CsrfHeader, csrf);
        return await client.SendAsync(request);
    }

    internal static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    internal static async Task<string?> ReadCodeAsync(HttpResponseMessage response)
    {
        using var problem = await ApiFixture.ReadProblemAsync(response);
        return problem.RootElement.GetProperty("code").GetString();
    }

    internal static async Task<Member> AddMemberAsync(
        ApiFixture fixture,
        AppRole? role = null,
        string? email = null,
        bool systemAccount = false) =>
        await fixture.AddMemberAsync(email ?? Email(), role, systemAccount);

    internal static async Task<Member> AddMemberAsync(
        SharedApiFixture fixture,
        AppRole? role = null,
        string? email = null,
        bool systemAccount = false) =>
        await fixture.AddMemberAsync(email ?? Email(), role, systemAccount);

    // Miembro de baja con datos inventados. Se escribe directamente porque
    // ApiFixture no expone la baja.
    internal static async Task<Member> AddLeftMemberAsync(
        ApiFixture fixture,
        AppRole? role = null,
        string? email = null,
        DateOnly? joinedOn = null,
        DateOnly? leftOn = null)
    {
        var member = await fixture.AddMemberAsync(email ?? Email(), role);
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var tracked = await db.Members.SingleAsync(m => m.Id == member.Id);
        tracked.JoinedOn = joinedOn ?? new DateOnly(2025, 1, 10);
        tracked.LeftOn = leftOn ?? new DateOnly(2026, 1, 31);
        tracked.LeaveReason = LeaveReason.Voluntary;
        await db.SaveChangesAsync();
        return tracked;
    }

    internal static async Task<FeeType> AddMonthlyFeeTypeAsync(
        ApiFixture fixture,
        string name = "Cuota mensual inventada",
        decimal amount = 15m)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var type = TestData.FeeType(name, FeeKind.Periodic, FeePeriod.Monthly, amount);
        db.FeeTypes.Add(type);
        await db.SaveChangesAsync();
        return type;
    }

    internal static async Task AddFeeChargeAsync(ApiFixture fixture, int memberId)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var typeId = db.FeeTypes.Select(t => t.Id).FirstOrDefault();
        if (typeId == 0)
        {
            var type = TestData.FeeType();
            db.FeeTypes.Add(type);
            await db.SaveChangesAsync();
            typeId = type.Id;
        }

        db.FeeCharges.Add(TestData.FeeCharge(memberId, typeId));
        await db.SaveChangesAsync();
    }

    internal static async Task AddHistoryAsync(
        ApiFixture fixture, int memberId, int byMemberId, MemberHistoryKind kind)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        db.MemberHistoryEntries.Add(new MemberHistoryEntry
        {
            MemberId = memberId,
            ByMemberId = byMemberId,
            OccurredAtUtc = fixture.Time.GetUtcNow().UtcDateTime,
            Kind = kind,
        });
        await db.SaveChangesAsync();
    }

    internal static async Task<Member> GetMemberAsync(ApiFixture fixture, int memberId)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.Members.AsNoTracking().SingleAsync(m => m.Id == memberId);
    }

    internal static async Task<int> CountOutboxAsync(ApiFixture fixture)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.OutboxMessages.CountAsync();
    }
}
