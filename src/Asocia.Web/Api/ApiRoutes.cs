using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Authorization;
using Asocia.Web.Auth;

namespace Asocia.Web.Api;

// Punto unico de registro de la API versionada. Cada modulo llama a
// endpoints.ApiV1() y anade sus rutas; el grupo ya trae la politica Member
// por defecto y el filtro de antiforgery. La documentacion para los workers
// esta en docs/agentes/api.md.
public static class ApiRoutes
{
    public const string Prefix = "/api/v1";

    public static RouteGroupBuilder ApiV1(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup(Prefix);
        group.RequireAuthorization(Policies.Member);
        group.AddEndpointFilter<ApiAntiforgeryFilter>();
        return group;
    }
}
