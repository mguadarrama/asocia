using System.Net.Http.Json;
using System.Text.Json;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api;

// Ayudas locales del modulo Api (la carpeta Support es un contrato
// compartido y no se toca). Cada test usa su propia base de datos temporal
// y su propio cliente con cookies, sin seguir redirecciones.
internal sealed class ApiFixture : IDisposable
{
    private readonly TempDataPath _data = new();
    private readonly AsociaWebFactory _inner;
    private readonly WebApplicationFactory<Program> _factory;

    internal FakeTimeProvider Time => _inner.Time;

    internal string DataPath => _data.Path;

    internal HttpClient Client { get; }

    internal IServiceProvider Services => _factory.Services;

    internal ApiFixture(
        bool realAuthentication = false,
        Action<IServiceCollection>? configureServices = null,
        Action<IWebHostBuilder>? configureBuilder = null)
    {
        _inner = new AsociaWebFactory(_data.Path) { UseRealAuthentication = realAuthentication };
        _factory = _inner.WithWebHostBuilder(builder =>
        {
            configureBuilder?.Invoke(builder);
            builder.ConfigureTestServices(services => configureServices?.Invoke(services));
        });
        Client = NewClient();
    }

    internal HttpClient NewClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    public void Dispose()
    {
        Client.Dispose();
        _factory.Dispose();
        _data.Dispose();
    }

    internal async Task<Member> AddMemberAsync(
        string email = "socia@example.org",
        AppRole? role = null,
        bool systemAccount = false)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(email: email);
        member.IsSystemAccount = systemAccount;
        db.Members.Add(member);
        await db.SaveChangesAsync();

        if (role.HasValue)
        {
            db.MemberRoles.Add(TestData.Role(member.Id, role.Value));
            await db.SaveChangesAsync();
        }

        return member;
    }

    // Enlace magico valido insertado directamente: la emision por email
    // tiene su propio test en Auth, aqui solo importa consumirlo por API.
    internal async Task<string> AddMagicLinkTokenAsync(int memberId, string token = "api-test-token")
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var now = Time.GetUtcNow().UtcDateTime;
        db.MagicLinkTokens.Add(new Asocia.Core.Auth.MagicLinkToken
        {
            MemberId = memberId,
            TokenHash = Asocia.Core.Auth.MagicLinkTokens.Hash(token),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(15),
        });
        await db.SaveChangesAsync();
        return token;
    }

    internal async Task<string> GetCsrfTokenAsync()
    {
        var response = await Client.GetAsync("/api/v1/auth/csrf");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("token").GetString() ?? "";
    }

    internal Task<HttpResponseMessage> PostJsonAsync(string url, object body, string? csrfToken = null) =>
        SendJsonAsync(HttpMethod.Post, url, body, csrfToken);

    internal async Task<HttpResponseMessage> SendJsonAsync(
        HttpMethod method,
        string url,
        object? body,
        string? csrfToken = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (csrfToken is not null)
        {
            request.Headers.Add("X-XSRF-TOKEN", csrfToken);
        }

        return await Client.SendAsync(request);
    }

    internal HttpClient AuthenticatedClient(int memberId)
    {
        var client = NewClient();
        client.DefaultRequestHeaders.Add(TestAuth.MemberHeader, memberId.ToString());
        return client;
    }

    internal static async Task<JsonDocument> ReadProblemAsync(HttpResponseMessage response)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }
}
