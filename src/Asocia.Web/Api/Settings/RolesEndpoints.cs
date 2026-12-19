using System.ComponentModel.DataAnnotations;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Web.Auth;

namespace Asocia.Web.Api.Settings;

// Lecturas y acciones de Ajustes → Roles. Las reglas de negocio (ultimo
// administrador, cuenta tecnica solo Admin, email unico) siguen en los
// servicios; aqui solo se valida la forma de la entrada y se traduce el
// resultado.
public static class RolesEndpoints
{
    public static RouteGroupBuilder MapRolesApi(this RouteGroupBuilder api)
    {
        api.MapGet("/roles", ListAsync)
            .RequireAuthorization(Policies.SettingsRead)
            .WithName("RolesList")
            .WithTags("Settings")
            .Produces<RolesResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapPut("/roles/{memberId:int}", UpdateAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("RolesUpdate")
            .WithTags("Settings")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapPost("/roles/system-accounts", CreateSystemAccountAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("RolesSystemAccountsCreate")
            .WithTags("Settings")
            .Produces<SystemAccountCreatedResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapPost("/roles/system-accounts/{memberId:int}/activate", ActivateAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("RolesSystemAccountsActivate")
            .WithTags("Settings")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapPost("/roles/system-accounts/{memberId:int}/deactivate", DeactivateAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("RolesSystemAccountsDeactivate")
            .WithTags("Settings")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapDelete("/roles/system-accounts/{memberId:int}", DeleteSystemAccountAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("RolesSystemAccountsDelete")
            .WithTags("Settings")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return api;
    }

    private static async Task<IResult> ListAsync(
        string? query,
        IRoleAssignmentService roles,
        ICurrentMember current,
        CancellationToken ct)
    {
        var members = await roles.ListRoleHoldersAsync(query, ct);
        var accounts = await roles.ListSystemAccountsAsync(current.MemberId, ct);
        return Results.Ok(RolesMapper.ToResponse(members, accounts));
    }

    private static async Task<IResult> UpdateAsync(
        int memberId,
        RolesUpdateRequest request,
        IRoleAssignmentService roles,
        ICurrentMember current,
        CancellationToken ct)
    {
        var result = await roles.SetRolesAsync(
            memberId, request.Roles ?? [], current.MemberId, ct);

        return result switch
        {
            RoleAssignmentResult.Ok => Results.NoContent(),
            RoleAssignmentResult.MemberNotFound =>
                ApiResults.NotFound(SettingsErrorCodes.MemberNotFound),
            RoleAssignmentResult.LastAdmin =>
                ApiResults.Conflict(SettingsErrorCodes.LastAdmin),
            RoleAssignmentResult.SystemAccountOnlyAdmin =>
                ApiResults.Conflict(SettingsErrorCodes.SystemAccountOnlyAdmin),
            _ => ApiResults.Problem(
                StatusCodes.Status500InternalServerError, ApiErrorCodes.InternalError),
        };
    }

    private static async Task<IResult> CreateSystemAccountAsync(
        SystemAccountCreateRequest request,
        ISystemAccountManagementService accounts,
        CancellationToken ct)
    {
        if (ValidateSystemAccount(request) is { } invalid)
        {
            return invalid;
        }

        var created = await accounts.CreateAccountAsync(request.FirstName, request.Email, ct);
        if (created.Error != SystemAccountError.None)
        {
            return SystemAccountProblem(created.Error);
        }

        return Results.Created(
            $"/api/v1/roles/system-accounts/{created.MemberId}",
            new SystemAccountCreatedResponse(created.MemberId!.Value));
    }

    private static Task<IResult> ActivateAsync(
        int memberId,
        ISystemAccountManagementService accounts,
        ICurrentMember current,
        CancellationToken ct) =>
        SetActiveAsync(memberId, active: true, accounts, current, ct);

    private static Task<IResult> DeactivateAsync(
        int memberId,
        ISystemAccountManagementService accounts,
        ICurrentMember current,
        CancellationToken ct) =>
        SetActiveAsync(memberId, active: false, accounts, current, ct);

    private static async Task<IResult> SetActiveAsync(
        int memberId,
        bool active,
        ISystemAccountManagementService accounts,
        ICurrentMember current,
        CancellationToken ct)
    {
        var result = await accounts.SetActiveAsync(memberId, active, current.MemberId, ct);
        return result == SystemAccountError.None
            ? Results.NoContent()
            : SystemAccountProblem(result);
    }

    private static async Task<IResult> DeleteSystemAccountAsync(
        int memberId,
        ISystemAccountManagementService accounts,
        ICurrentMember current,
        CancellationToken ct)
    {
        var result = await accounts.DeleteAsync(memberId, current.MemberId, ct);
        return result == SystemAccountError.None
            ? Results.NoContent()
            : SystemAccountProblem(result);
    }

    // Mismas comprobaciones que SystemAccountManager.CreateAsync, para
    // devolver validation.failed por campo antes de tocar la base de datos.
    private static IResult? ValidateSystemAccount(SystemAccountCreateRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        var firstName = request.FirstName?.Trim() ?? "";
        if (firstName.Length == 0)
        {
            errors["firstName"] = ["required"];
        }
        else if (firstName.Length > 100)
        {
            errors["firstName"] = ["max_length"];
        }

        var email = request.Email?.Trim() ?? "";
        if (email.Length == 0)
        {
            errors["email"] = ["required"];
        }
        else if (email.Length > 254 || !new EmailAddressAttribute().IsValid(email))
        {
            errors["email"] = ["email"];
        }

        return errors.Count == 0 ? null : ApiResults.Validation(errors);
    }

    private static IResult SystemAccountProblem(SystemAccountError error) =>
        error switch
        {
            SystemAccountError.NotFound =>
                ApiResults.NotFound(SettingsErrorCodes.SystemAccountNotFound),
            SystemAccountError.NotSystemAccount =>
                ApiResults.Conflict(SettingsErrorCodes.NotSystemAccount),
            SystemAccountError.EmailTaken =>
                ApiResults.Conflict(SettingsErrorCodes.EmailTaken),
            SystemAccountError.OwnAccount =>
                ApiResults.Conflict(SettingsErrorCodes.OwnAccount),
            SystemAccountError.LastAdmin =>
                ApiResults.Conflict(SettingsErrorCodes.LastAdmin),
            SystemAccountError.HasLinkedData =>
                ApiResults.Conflict(SettingsErrorCodes.SystemAccountHasData),
            SystemAccountError.NotAdmin =>
                ApiResults.Conflict(SettingsErrorCodes.NotAdmin),
            SystemAccountError.AlreadySystemAccount =>
                ApiResults.Conflict(SettingsErrorCodes.AlreadySystemAccount),
            SystemAccountError.MemberHasData =>
                ApiResults.Conflict(SettingsErrorCodes.MemberHasData),
            SystemAccountError.NameRequired =>
                ApiResults.Validation(new Dictionary<string, string[]>
                {
                    ["firstName"] = ["required"],
                }),
            SystemAccountError.NameTooLong =>
                ApiResults.Validation(new Dictionary<string, string[]>
                {
                    ["firstName"] = ["max_length"],
                }),
            SystemAccountError.EmailRequired =>
                ApiResults.Validation(new Dictionary<string, string[]>
                {
                    ["email"] = ["required"],
                }),
            SystemAccountError.InvalidEmail =>
                ApiResults.Validation(new Dictionary<string, string[]>
                {
                    ["email"] = ["email"],
                }),
            _ => ApiResults.Problem(
                StatusCodes.Status500InternalServerError, ApiErrorCodes.InternalError),
        };
}
