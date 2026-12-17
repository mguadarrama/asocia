using System.Net.Http.Json;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Support;

// Fabrica compartida por los casos de una misma clase de tests de permisos
// (IClassFixture<SharedApiFixture>). Arranca la app una sola vez con su
// propio DataPath temporal; los casos solo comprueban codigos de autorizacion
// y anaden socios para autenticarse, sin depender de datos de otros casos ni
// cambiar ajustes. Los tests que escriben datos siguen con su ApiFixture.
//
// Tarea 261: los casos de un Theory de la misma clase se ejecutan en serie,
// asi que antes cada uno pagaba un arranque completo de la app. Con la
// fabrica compartida se paga uno solo por clase.
public sealed class SharedApiFixture : IDisposable
{
    private readonly TempDataPath _data = new();
    private readonly AsociaWebFactory _inner;
    private readonly HttpClient _client;

    public SharedApiFixture()
    {
        _inner = new AsociaWebFactory(_data.Path);
        _client = NewClient();
    }

    public FakeTimeProvider Time => _inner.Time;

    public string DataPath => _data.Path;

    public HttpClient Client => _client;

    public IServiceProvider Services => _inner.Services;

    public HttpClient NewClient() =>
        _inner.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

    public HttpClient AuthenticatedClient(int memberId)
    {
        var client = NewClient();
        client.DefaultRequestHeaders.Add(TestAuth.MemberHeader, memberId.ToString());
        return client;
    }

    // Como en ApiFixture, pero si el email ya existe en la base compartida se
    // le anade un sufijo unico: varios casos de permisos usan el email por
    // defecto y la base comun no debe chocar con la restriccion de email.
    public async Task<Member> AddMemberAsync(
        string? email = null,
        AppRole? role = null,
        bool systemAccount = false)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        if (email is not null && await db.Members.AnyAsync(m => m.Email == email))
        {
            var at = email.LastIndexOf('@');
            email = at > 0
                ? $"{email[..at]}-{Guid.NewGuid():N}{email[at..]}"
                : $"{email}-{Guid.NewGuid():N}";
        }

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

    public Task<HttpResponseMessage> PostJsonAsync(string url, object body, string? csrfToken = null) =>
        SendJsonAsync(HttpMethod.Post, url, body, csrfToken);

    public async Task<HttpResponseMessage> SendJsonAsync(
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

        return await _client.SendAsync(request);
    }

    public void Dispose()
    {
        _client.Dispose();
        _inner.Dispose();
        _data.Dispose();
    }
}
