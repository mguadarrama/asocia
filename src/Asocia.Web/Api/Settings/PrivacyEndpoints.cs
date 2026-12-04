using Asocia.Core.Settings;
using Asocia.Web.Auth;

namespace Asocia.Web.Api.Settings;

// Lecturas y acciones de Ajustes → Privacidad. La confirmacion escrita se
// revalida en el servicio; los errores con codigo los traduce
// SettingsExceptionTranslator.
public static class PrivacyEndpoints
{
    public static RouteGroupBuilder MapPrivacyApi(this RouteGroupBuilder api)
    {
        api.MapGet("/privacy", GetAsync)
            .RequireAuthorization(Policies.SettingsRead)
            .WithName("PrivacyGet")
            .WithTags("Settings")
            .Produces<PrivacyResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapGet("/privacy/candidate-count", GetCandidateCountAsync)
            .RequireAuthorization(Policies.SettingsRead)
            .WithName("PrivacyCandidateCount")
            .WithTags("Settings")
            .Produces<PrivacyCandidateCountResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapPut("/privacy/notice", SaveNoticeAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("PrivacyNoticeUpdate")
            .WithTags("Settings")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapPost("/privacy/candidates/{memberId:int}/anonymize", AnonymizeAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("PrivacyCandidateAnonymize")
            .WithTags("Settings")
            .Produces<PrivacyAnonymizedResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapPost("/privacy/anonymize-all", AnonymizeAllAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("PrivacyAnonymizeAll")
            .WithTags("Settings")
            .Produces<PrivacyAnonymizedResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return api;
    }

    private static async Task<IResult> GetAsync(
        IPrivacySettingsService privacy,
        CancellationToken ct)
    {
        var page = await privacy.GetAsync(ct);
        return Results.Ok(PrivacyMapper.ToResponse(page));
    }

    private static async Task<IResult> GetCandidateCountAsync(
        IPrivacySettingsService privacy,
        CancellationToken ct)
    {
        var count = await privacy.GetCandidateCountAsync(ct);
        return Results.Ok(new PrivacyCandidateCountResponse(count));
    }

    private static async Task<IResult> SaveNoticeAsync(
        PrivacyNoticeRequest request,
        IPrivacySettingsService privacy,
        CancellationToken ct)
    {
        if ((request.PrivacyNotice?.Trim().Length ?? 0) > PrivacyRules.NoticeMaxLength)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["privacyNotice"] = ["max_length"],
            });
        }

        await privacy.SaveNoticeAsync(
            new PrivacyNoticeCommand(request.PrivacyNotice), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> AnonymizeAsync(
        int memberId,
        PrivacyConfirmRequest request,
        IPrivacySettingsService privacy,
        ICurrentMember current,
        CancellationToken ct)
    {
        if (current.MemberId is not { } adminId)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        var anonymized = await privacy.AnonymizeAsync(
            new PrivacyAnonymizeCommand(memberId, adminId, request.Confirmation), ct);
        return Results.Ok(new PrivacyAnonymizedResponse(anonymized));
    }

    private static async Task<IResult> AnonymizeAllAsync(
        PrivacyConfirmRequest request,
        IPrivacySettingsService privacy,
        ICurrentMember current,
        CancellationToken ct)
    {
        if (current.MemberId is not { } adminId)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        var anonymized = await privacy.AnonymizeAllAsync(
            new PrivacyAnonymizeAllCommand(adminId, request.Confirmation), ct);
        return Results.Ok(new PrivacyAnonymizedResponse(anonymized));
    }
}
