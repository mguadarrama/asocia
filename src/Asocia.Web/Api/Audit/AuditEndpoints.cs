using Asocia.Core.Audit;
using Asocia.Web.Auth;
using Microsoft.AspNetCore.Mvc;

namespace Asocia.Web.Api.Audit;

// DTOs del registro de auditoria. ActorRoles viaja como la cadena que se
// guardo; el cliente la parte para enseñar los cargos.
public sealed record AuditEntryResponse(
    int Id,
    DateTime OccurredAtUtc,
    int? ActorMemberId,
    string? ActorName,
    string ActorRoles,
    string Action,
    string? TargetType,
    string? TargetId,
    string? Details);

public sealed record AuditListResponse(
    IReadOnlyList<AuditEntryResponse> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

public static class AuditEndpoints
{
    private const int DefaultPageSize = 50;

    private const int MaxPageSize = 200;

    public static RouteGroupBuilder MapAuditApi(this RouteGroupBuilder api)
    {
        api.MapGet("/audit", ListAsync)
            .RequireAuthorization(Policies.SettingsRead)
            .WithName("AuditList")
            .WithTags("Audit")
            .Produces<AuditListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return api;
    }

    private static async Task<IResult> ListAsync(
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        IAuditLog audit,
        CancellationToken ct)
    {
        var pageNumber = page ?? 1;
        if (pageNumber < 1)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["page"] = ["min"],
            });
        }

        var size = pageSize ?? DefaultPageSize;
        if (size is < 1 or > MaxPageSize)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["pageSize"] = ["range"],
            });
        }

        var result = await audit.ListAsync(pageNumber, size, ct);

        return Results.Ok(new AuditListResponse(
            [.. result.Items.Select(e => new AuditEntryResponse(
                e.Id,
                e.OccurredAtUtc,
                e.ActorMemberId,
                e.ActorName,
                e.ActorRoles,
                e.Action,
                e.TargetType,
                e.TargetId,
                e.Details))],
            result.TotalCount,
            result.Page,
            result.PageSize,
            result.TotalPages));
    }
}
