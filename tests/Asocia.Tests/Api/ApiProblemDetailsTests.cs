using System.Net;
using Asocia.Web.Api;
using Asocia.Web.Auth;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Asocia.Tests.Api;

// Errores de la API: los no controlados salen como 500 internal.error sin
// detalles internos, y cada modulo puede traducir sus excepciones de
// dominio con un codigo propio.
public sealed class ApiProblemDetailsTests
{
    // Se sustituye el servicio que usa /api/v1/me para que la excepcion
    // salga del endpoint (no de un middleware anterior a la API).
    private sealed class ThrowingSignInService(Exception exception) : IMemberSignInService
    {
        public Task<SignedInMember?> SignInWithMagicLinkAsync(
            string? token, CancellationToken ct = default) =>
            Task.FromException<SignedInMember?>(exception);

        public Task SignOutAsync() => Task.CompletedTask;

        public Task<SignedInMember?> FindAsync(int memberId, CancellationToken ct = default) =>
            Task.FromException<SignedInMember?>(exception);
    }

    private sealed class TestDomainException : Exception;

    private sealed class TestDomainExceptionTranslator : IApiExceptionTranslator
    {
        public ApiProblem? Translate(Exception exception) =>
            exception is TestDomainException
                ? new ApiProblem(StatusCodes.Status409Conflict, "test.domain_conflict")
                : null;
    }

    [Fact]
    public async Task UnhandledException_Returns500InternalError_WithoutInternalDetail()
    {
        using var fixture = new ApiFixture(configureServices: services =>
        {
            services.RemoveAll<IMemberSignInService>();
            services.AddScoped<IMemberSignInService>(
                _ => new ThrowingSignInService(new InvalidOperationException("detalle secreto")));
        });
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await client.GetAsync("/api/v1/me");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("detalle secreto", raw);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("internal.error", problem.RootElement.GetProperty("code").GetString());
        Assert.False(problem.RootElement.TryGetProperty("detail", out _));
    }

    [Fact]
    public async Task ModuleTranslator_TurnsDomainExceptionIntoProblemDetails()
    {
        using var fixture = new ApiFixture(configureServices: services =>
        {
            services.RemoveAll<IMemberSignInService>();
            services.AddScoped<IMemberSignInService>(
                _ => new ThrowingSignInService(new TestDomainException()));
            services.AddSingleton<IApiExceptionTranslator>(new TestDomainExceptionTranslator());
        });
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await client.GetAsync("/api/v1/me");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("test.domain_conflict", problem.RootElement.GetProperty("code").GetString());
    }
}
