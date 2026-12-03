using System.Net;
using Asocia.Web.Api;
using Asocia.Web.Api.Members;
using Asocia.Web.Api.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api;

// Los traductores de excepciones van en los metadatos del grupo de rutas del
// modulo: el middleware solo prueba los del endpoint que ha fallado. La misma
// excepcion puede dar un codigo distinto en cada modulo, y si el endpoint no
// tiene traductor se aplica el error comun.
public sealed class ApiExceptionTranslatorScopeTests
{
    // Tres endpoints de test con la misma excepcion: dos con el traductor de
    // un modulo real y uno sin traductor.
    private sealed class ScopedEndpointsFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseEndpoints(endpoints =>
            {
                var members = endpoints.MapGroup("/api/v1/__test/scope/members");
                members.WithApiExceptionTranslator<MembersExceptionTranslator>();
                members.MapGet("/missing", ThrowKeyNotFound);

                var settings = endpoints.MapGroup("/api/v1/__test/scope/settings");
                settings.WithApiExceptionTranslator<SettingsExceptionTranslator>();
                settings.MapGet("/missing", ThrowKeyNotFound);

                endpoints.MapGet("/api/v1/__test/scope/plain/missing", ThrowKeyNotFound);
            });
        };
    }

    private static IResult ThrowKeyNotFound() => throw new KeyNotFoundException();

    private static ApiFixture CreateFixture() =>
        new(configureServices: services =>
            services.AddSingleton<IStartupFilter, ScopedEndpointsFilter>());

    [Fact]
    public async Task SameException_TwoModules_UsesOnlyEachModulesTranslator()
    {
        using var fixture = CreateFixture();

        var members = await fixture.Client.GetAsync("/api/v1/__test/scope/members/missing");
        var settings = await fixture.Client.GetAsync("/api/v1/__test/scope/settings/missing");

        Assert.Equal(HttpStatusCode.NotFound, members.StatusCode);
        using var membersProblem = await ApiFixture.ReadProblemAsync(members);
        Assert.Equal(
            "members.not_found", membersProblem.RootElement.GetProperty("code").GetString());

        Assert.Equal(HttpStatusCode.NotFound, settings.StatusCode);
        using var settingsProblem = await ApiFixture.ReadProblemAsync(settings);
        Assert.Equal(
            "settings.member_not_found",
            settingsProblem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task ExceptionWithoutTranslator_ReturnsInternalError()
    {
        using var fixture = CreateFixture();

        var response = await fixture.Client.GetAsync("/api/v1/__test/scope/plain/missing");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("internal.error", problem.RootElement.GetProperty("code").GetString());
    }
}
