using Asocia.Core.Home;
using Asocia.Core.Members;
using Asocia.Web.Auth;

namespace Asocia.Web.Api.Home;

// Resumen de la página de Inicio. El endpoint es fino: lee la identidad y sus
// roles de la sesión y delega en IHomeSummaryService, que devuelve solo los
// bloques que el rol permite.
public static class HomeEndpoints
{
    public static RouteGroupBuilder MapHomeApi(this RouteGroupBuilder api)
    {
        api.MapGet("/home/summary", GetAsync)
            .WithName("HomeSummary")
            .WithTags("Home")
            .Produces<HomeSummaryResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return api;
    }

    private static async Task<IResult> GetAsync(
        ICurrentMember current,
        IHomeSummaryService summary,
        CancellationToken ct)
    {
        if (current.MemberId is not { } memberId)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        var roles = new[] { AppRole.Treasurer, AppRole.Secretary, AppRole.President, AppRole.Admin }
            .Where(current.IsInRole)
            .ToList();

        var result = await summary.GetAsync(new HomeSummaryRequest(memberId, roles), ct);
        return Results.Ok(HomeSummaryMapper.ToResponse(result));
    }
}
