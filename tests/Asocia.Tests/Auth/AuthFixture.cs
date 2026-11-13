using System.Text.RegularExpressions;
using Asocia.Core.Members;
using Asocia.Infrastructure.Email;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Auth;

// Ayudas locales del modulo Auth (la carpeta Support es un contrato
// compartido y no se toca): fabrica con autenticacion real, sin el
// dispatcher en segundo plano y con ajustes Auth por test.
internal sealed class AuthFixture : IDisposable
{
    private readonly TempDataPath _data = new();
    private readonly AsociaWebFactory _inner;
    private readonly WebApplicationFactory<Program> _factory;

    internal FakeTimeProvider Time => _inner.Time;

    internal HttpClient Client { get; }

    internal IServiceProvider Services => _factory.Services;

    internal AuthFixture(
        IDictionary<string, string?>? settings = null,
        string? environment = null,
        Action<IServiceCollection>? configure = null)
    {
        _inner = new AsociaWebFactory(_data.Path) { UseRealAuthentication = true };
        _factory = _inner.WithWebHostBuilder(builder =>
        {
            if (environment is not null)
            {
                builder.UseEnvironment(environment);
            }

            foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureTestServices(services =>
            {
                var hosted = services.FirstOrDefault(d => d.ImplementationType == typeof(OutboxDispatcher));
                if (hosted is not null)
                {
                    services.Remove(hosted);
                }

                configure?.Invoke(services);
            });
        });
        Client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public void Dispose()
    {
        Client.Dispose();
        _factory.Dispose();
        _data.Dispose();
    }

    internal static Dictionary<string, string?> Settings(
        string? publicBaseUrl = "https://associacio.example",
        string? bootstrapAdmin = null) =>
        new()
        {
            ["Auth:PublicBaseUrl"] = publicBaseUrl,
            ["Auth:BootstrapAdminEmail"] = bootstrapAdmin,
        };

    internal static async Task<Member> AddMemberAsync(
        IServiceProvider services,
        string email,
        string? culture = null,
        bool active = true,
        AppRole? role = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var member = TestData.Member(email: email);
        member.PreferredCulture = culture;
        if (!active)
        {
            member.LeftOn = DateOnly.FromDateTime(now);
            member.LeaveReason = LeaveReason.Voluntary;
        }

        db.Members.Add(member);
        await db.SaveChangesAsync();

        if (role.HasValue)
        {
            db.MemberRoles.Add(TestData.Role(member.Id, role.Value));
            await db.SaveChangesAsync();
        }

        return member;
    }

    internal static async Task<string> AntiforgeryTokenAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.EnsureSuccessStatusCode();
        return ExtractFirstAntiforgeryToken(await response.Content.ReadAsStringAsync());
    }

    internal static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client,
        string url,
        Dictionary<string, string> form,
        string? token = null)
    {
        token ??= await AntiforgeryTokenAsync(client, GetUrl(url));
        form["__RequestVerificationToken"] = token;
        return await client.PostAsync(url, new FormUrlEncodedContent(form));
    }

    internal static string ExtractTokenFromOutbox(string body)
    {
        var match = Regex.Match(body, @"token=([A-Za-z0-9\-_]+)");
        Assert.True(match.Success, "El email no trae enlace con token.");
        return match.Groups[1].Value;
    }

    private static string GetUrl(string url)
    {
        var query = url.IndexOf('?');
        return query < 0 ? url : url[..query];
    }

    internal static string ExtractFirstAntiforgeryToken(string html)
    {
        var input = Regex.Match(html, @"<input[^>]*name=""__RequestVerificationToken""[^>]*>");
        Assert.True(input.Success, "La página no trae token antifalsificación.");
        var value = Regex.Match(input.Value, @"value=""([^""]+)""");
        Assert.True(value.Success, "El token antifalsificación no tiene valor.");
        return value.Groups[1].Value;
    }
}
