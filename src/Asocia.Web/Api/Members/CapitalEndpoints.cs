using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Web.Auth;

namespace Asocia.Web.Api.Members;

// Capital social de los socios (cooperativas). Las lecturas son de la Junta
// y del propio socio (lo suyo); apuntar, corregir y borrar, de Tesorero y
// Admin. Si la entidad no es una cooperativa, todas las rutas responden
// capital.disabled.
public static class CapitalEndpoints
{
    // Mismo limite que el concepto de un movimiento de caja.
    private const int MaxConceptLength = 500;

    public static RouteGroupBuilder MapCapitalApi(this RouteGroupBuilder api)
    {
        api.MapGet("/capital", GetOverviewAsync)
            .RequireAuthorization(Policies.Board)
            .WithName("CapitalOverview")
            .WithTags("Capital")
            .Produces<CapitalOverviewResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // El socio puede leer su capital; la Junta, el de cualquiera. La
        // politica Member sola no basta: el endpoint decide quien es quien.
        api.MapGet("/members/{id:int}/capital", GetMemberCapitalAsync)
            .RequireAuthorization(Policies.Member)
            .WithName("MemberCapitalGet")
            .WithTags("Capital")
            .Produces<MemberCapitalResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapPost("/members/{id:int}/capital", AddAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("MemberCapitalAdd")
            .WithTags("Capital")
            .Produces<CapitalEntryResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapPut("/members/{id:int}/capital/{entryId:int}", UpdateAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("MemberCapitalUpdate")
            .WithTags("Capital")
            .Produces<CapitalEntryResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapDelete("/members/{id:int}/capital/{entryId:int}", DeleteAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("MemberCapitalDelete")
            .WithTags("Capital")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return api;
    }

    private static async Task<IResult> GetOverviewAsync(
        ICapitalContributionService capital, CancellationToken ct)
    {
        var overview = await capital.GetOverviewAsync(ct);
        return Results.Ok(CapitalMapper.ToResponse(overview));
    }

    private static async Task<IResult> GetMemberCapitalAsync(
        int id,
        ICapitalContributionService capital,
        ICurrentMember current,
        CancellationToken ct)
    {
        if (!CanRead(memberId: id, current))
        {
            return ApiResults.Forbidden(ApiErrorCodes.AuthForbidden);
        }

        var data = await capital.GetMemberCapitalAsync(id, ct);
        return data is null
            ? ApiResults.NotFound(MemberErrorCodes.NotFound)
            : Results.Ok(CapitalMapper.ToResponse(data));
    }

    private static async Task<IResult> AddAsync(
        int id,
        CapitalEntryRequest request,
        ICapitalContributionService capital,
        ICurrentMember current,
        CancellationToken ct)
    {
        if (Validate(request) is { } invalid)
        {
            return invalid;
        }

        var entry = await capital.AddAsync(
            request.ToCommand(id, current.MemberId), ct);

        return Results.Created(
            $"/api/v1/members/{id}/capital/{entry.Id}", CapitalMapper.ToResponse(entry));
    }

    private static async Task<IResult> UpdateAsync(
        int id,
        int entryId,
        CapitalEntryRequest request,
        ICapitalContributionService capital,
        ICurrentMember current,
        CancellationToken ct)
    {
        if (Validate(request) is { } invalid)
        {
            return invalid;
        }

        var entry = await capital.UpdateAsync(
            id, entryId, request.ToCommand(id, current.MemberId), ct);

        return Results.Ok(CapitalMapper.ToResponse(entry));
    }

    private static async Task<IResult> DeleteAsync(
        int id,
        int entryId,
        ICapitalContributionService capital,
        ICurrentMember current,
        CancellationToken ct)
    {
        await capital.DeleteAsync(id, entryId, current.MemberId, ct);
        return Results.NoContent();
    }

    // Junta entera o el propio socio. El Tesorero, el Secretario y el
    // Presidente consultan; el Admin lo ve todo.
    private static bool CanRead(int memberId, ICurrentMember current) =>
        current.MemberId == memberId
        || current.IsInRole(AppRole.Treasurer)
        || current.IsInRole(AppRole.Secretary)
        || current.IsInRole(AppRole.President)
        || current.IsInRole(AppRole.Admin);

    // Mismas comprobaciones que el servicio, para devolver el error en el
    // campo del formulario (el POST se puede manipular; el servicio revalida).
    private static IResult? Validate(CapitalEntryRequest request)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);

        if (request.EntryDate is null)
        {
            errors["entryDate"] = ["required"];
        }

        if (request.Amount is null)
        {
            errors["amount"] = ["required"];
        }
        else if (request.Amount.Value == 0m)
        {
            errors["amount"] = ["not_zero"];
        }
        else if (MoneyRules.HasMoreThanTwoDecimals(request.Amount.Value))
        {
            errors["amount"] = ["too_many_decimals"];
        }

        if ((request.Concept?.Trim().Length ?? 0) > MaxConceptLength)
        {
            errors["concept"] = ["max_length"];
        }

        return errors.Count == 0 ? null : ApiResults.Validation(errors);
    }
}
