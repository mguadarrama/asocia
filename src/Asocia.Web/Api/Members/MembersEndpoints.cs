using System.Globalization;
using System.Text;
using Asocia.Core.Audit;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Settings;
using Asocia.Web.Audit;
using Asocia.Web.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace Asocia.Web.Api.Members;

// API de socios. Reutiliza los servicios de la oleada 1 (directorio,
// registro, altas y anonimizacion) con sus reglas y permisos. Las cuentas
// tecnicas no aparecen y dan 404.
public static class MembersEndpoints
{
    // Mismo limite que la pagina de importacion.
    private const long MaxImportBytes = 2 * 1024 * 1024;

    // La peticion entera (multipart) se corta antes de leerla: el CSV tiene
    // 2 MiB y el formulario necesita margen.
    private const long MaxImportRequestBytes = 3 * 1024 * 1024;

    private const int DefaultPageSize = 50;

    private const int MaxPageSize = 200;

    // El mismo margen que la pagina para confirmar la vista previa.
    private static readonly TimeSpan ImportPreviewLifetime = TimeSpan.FromMinutes(10);

    public static RouteGroupBuilder MapMembersApi(this RouteGroupBuilder api)
    {
        api.WithApiExceptionTranslator<MembersExceptionTranslator>();

        api.MapGet("/members", ListAsync)
            .RequireAuthorization(Policies.Board)
            .WithName("MembersList")
            .WithTags("Members")
            .Produces<MemberListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapGet("/members/export", ExportAsync)
            .RequireAuthorization(Policies.Secretary)
            .WithName("MembersExport")
            .WithTags("Members")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapGet("/members/import-sample", GetImportSampleAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("MembersImportSample")
            .WithTags("Members")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapGet("/members/new", GetCreateFormAsync)
            .RequireAuthorization(Policies.Secretary)
            .WithName("MembersCreateForm")
            .WithTags("Members")
            .Produces<MemberCreateFormResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapPost("/members", CreateAsync)
            .RequireAuthorization(Policies.Secretary)
            .WithName("MembersCreate")
            .WithTags("Members")
            .Produces<MemberSummaryResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapGet("/members/{id:int}", GetDetailsAsync)
            .RequireAuthorization(Policies.Board)
            .WithName("MembersDetails")
            .WithTags("Members")
            .Produces<MemberDetailsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        api.MapGet("/members/{id:int}/history", GetHistoryAsync)
            .RequireAuthorization(Policies.Board)
            .WithName("MembersHistory")
            .WithTags("Members")
            .Produces<MemberHistoryResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        api.MapGet("/members/{id:int}/edit-form", GetEditFormAsync)
            .RequireAuthorization(Policies.Secretary)
            .WithName("MembersEditForm")
            .WithTags("Members")
            .Produces<MemberEditFormResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        api.MapPut("/members/{id:int}", UpdateAsync)
            .RequireAuthorization(Policies.Secretary)
            .WithName("MembersUpdate")
            .WithTags("Members")
            .Produces<MemberSummaryResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // El email de una persona con cargo lo puede cambiar cualquier
        // cargo de la Junta, sin pasar por la edición completa. Para los
        // socios sin cargo el email se cambia con la edición normal.
        api.MapPut("/members/{id:int}/email", ChangeEmailAsync)
            .RequireAuthorization(Policies.Board)
            .WithName("MembersChangeEmail")
            .WithTags("Members")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        api.MapGet("/members/{id:int}/leave-form", GetLeaveFormAsync)
            .RequireAuthorization(Policies.Secretary)
            .WithName("MembersLeaveForm")
            .WithTags("Members")
            .Produces<MemberLeaveFormResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        api.MapPost("/members/{id:int}/leave", LeaveAsync)
            .RequireAuthorization(Policies.Secretary)
            .WithName("MembersLeave")
            .WithTags("Members")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapPut("/members/{id:int}/leave", UpdateLeaveAsync)
            .RequireAuthorization(Policies.Secretary)
            .WithName("MembersLeaveUpdate")
            .WithTags("Members")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapGet("/members/{id:int}/rejoin-form", GetRejoinFormAsync)
            .RequireAuthorization(Policies.Secretary)
            .WithName("MembersRejoinForm")
            .WithTags("Members")
            .Produces<MemberRejoinFormResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        api.MapPost("/members/{id:int}/rejoin", RejoinAsync)
            .RequireAuthorization(Policies.Secretary)
            .WithName("MembersRejoin")
            .WithTags("Members")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapPost("/members/{id:int}/invitations", InviteAsync)
            .RequireAuthorization(Policies.Secretary)
            .WithName("MembersInvite")
            .WithTags("Members")
            .Produces<MemberInvitationResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        api.MapPost("/members/invitations", InviteNeverLoggedInAsync)
            .RequireAuthorization(Policies.Secretary)
            .WithName("MembersInviteNeverLoggedIn")
            .WithTags("Members")
            .Produces<MemberInvitationsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapPost("/members/{id:int}/convert-to-system-account", ConvertToSystemAccountAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("MembersConvertToSystemAccount")
            .WithTags("Members")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapPost("/members/{id:int}/anonymize", AnonymizeAsync)
            .RequireAuthorization(Policies.Board)
            .WithName("MembersAnonymize")
            .WithTags("Members")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapPost("/members/imports/preview", PreviewImportAsync)
            .RequireAuthorization(Policies.Admin)
            .WithMetadata(new RequestSizeLimitAttribute(MaxImportRequestBytes))
            .Accepts<MemberImportRequest>("multipart/form-data")
            // El grupo ya valida el token con ApiAntiforgeryFilter. El
            // requisito automatico de los formularios exigiria UseAntiforgery,
            // que la API no monta (la base comun no se toca).
            .DisableAntiforgery()
            .WithName("MembersImportPreview")
            .WithTags("Members")
            .Produces<MemberImportPreviewResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge);

        api.MapPost("/members/imports/{token}/commit", CommitImportAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("MembersImportCommit")
            .WithTags("Members")
            .Produces<MemberImportCommitResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // Mis datos (RGPD) comparte grupo y politicas con el resto de socios.
        api.MapMeDataApi();

        // Capital social (cooperativas): /capital y /members/{id}/capital.
        api.MapCapitalApi();

        return api;
    }

    private static async Task<IResult> ListAsync(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        IMemberDirectoryService directory,
        IAssociationSettingsProvider settings,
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

        var result = await directory.ListAsync(
            new MemberListQuery(search, status, pageNumber, size), ct);

        return Results.Ok(new MemberListResponse(
            [.. result.Items.Select(MemberDtoMapper.ToResponse)],
            result.TotalCount,
            result.PageNumber,
            size,
            result.TotalPages,
            MemberDtoMapper.ToFilter(result.Status),
            (await settings.GetAsync(ct)).EntityKind == EntityKind.Cooperative));
    }

    private static async Task<IResult> ExportAsync(
        [FromQuery] string? search,
        [FromQuery] string? status,
        HttpContext http,
        IMemberDirectoryService directory,
        IAssociationSettingsProvider settings,
        IAuditLog audit,
        CancellationToken ct)
    {
        // La exportacion ignora la paginacion: es todo el registro filtrado.
        var rows = await directory.ExportAsync(new MemberListQuery(search, status), ct);

        // Toda descarga del registro queda anotada, la haga quien la haga.
        await audit.RecordAsync(
            new AuditRecord(
                AuditActions.MembersExport,
                AuditActor.MemberId(http),
                AuditActor.Roles(http)),
            ct);

        // El CSV lleva solo los campos necesarios para gestionar socios; la
        // columna de capital solo existe en las cooperativas.
        var cooperative =
            (await settings.GetAsync(ct)).EntityKind == EntityKind.Cooperative;
        var bytes = MemberCsvExporter.ExportRegister(rows, cooperative);
        return Results.File(bytes, "text/csv; charset=utf-8", "socios.csv");
    }

    private static async Task<IResult> GetImportSampleAsync(
        TimeProvider time, IAssociationSettingsProvider settings, CancellationToken ct)
    {
        var today = await AssociationClock.TodayAsync(time, settings, ct);
        var bytes = MemberCsvExporter.Export(
        [
            new MemberExportRow
            {
                MemberNumber = 1,
                FirstName = "Júlia",
                LastName = "Ferrer Casals",
                Email = "socia1@example.org",
                Phone = "600111222",
                NationalId = "00000001R",
                JoinedOn = today,
            },
            new MemberExportRow
            {
                MemberNumber = 2,
                FirstName = "Pau",
                LastName = "Vidal Rius",
                Email = "soci2@example.org",
                JoinedOn = today,
            },
        ]);
        return Results.File(bytes, "text/csv; charset=utf-8", "socios-ejemplo.csv");
    }

    private static async Task<IResult> GetCreateFormAsync(
        IMemberDirectoryService directory,
        CancellationToken ct)
    {
        var form = await directory.GetCreateFormAsync(ct);
        return Results.Ok(new MemberCreateFormResponse(
            form.NextMemberNumber,
            form.Today,
            MemberDtoMapper.ToResponse(form.MonthlyFeeTypes)));
    }

    private static async Task<IResult> CreateAsync(
        MemberInput input,
        IMemberDirectoryService directory,
        IMemberEnrollmentService enrollment,
        CancellationToken ct)
    {
        if (ValidateInput(input) is { } invalid)
        {
            return invalid;
        }

        Member member;
        try
        {
            member = await enrollment.RegisterAsync(
                new MemberRegistrationCommand(input.ToMember(), input.SendInvitation), ct);
        }
        catch (MemberValidationException exception)
        {
            return MembersResults.FromValidation(exception);
        }

        var summary = await directory.GetMemberAsync(member.Id, ct);
        return summary is null
            ? ApiResults.NotFound(MemberErrorCodes.NotFound)
            : Results.Created(
                $"{ApiRoutes.Prefix}/members/{member.Id}",
                MemberDtoMapper.ToResponse(summary));
    }

    private static async Task<IResult> GetDetailsAsync(
        int id,
        IMemberDirectoryService directory,
        ICurrentMember current,
        IAssociationSettingsProvider settings,
        CancellationToken ct)
    {
        var details = await directory.GetDetailsAsync(id, ct);
        if (details is null)
        {
            return ApiResults.NotFound(MemberErrorCodes.NotFound);
        }

        var member = details.Member;
        var isAdmin = current.IsInRole(AppRole.Admin);
        var isAnonymized = member.AnonymizedAtUtc is not null;

        // Anonimizar es de cualquier cargo de la Junta (politica Board); la
        // conversion en cuenta tecnica sigue siendo solo del Admin.
        var canAnonymize = !isAnonymized && !member.IsActive;

        return Results.Ok(new MemberDetailsResponse(
            MemberDtoMapper.ToResponse(member),
            isAnonymized,
            canAnonymize,
            canAnonymize && !details.RetentionElapsed,
            details.HasPendingCharges,
            details.RetentionElapsed,
            details.CanConvertToSystemAccount && isAdmin,
            details.HasBoardRole,
            details.InvitationStatus,
            details.InvitationStatusAtUtc,
            (await settings.GetAsync(ct)).EntityKind == EntityKind.Cooperative));
    }

    private static async Task<IResult> GetHistoryAsync(
        int id,
        IMemberDirectoryService directory,
        CancellationToken ct)
    {
        var details = await directory.GetDetailsAsync(id, ct);
        if (details is null)
        {
            return ApiResults.NotFound(MemberErrorCodes.NotFound);
        }

        return Results.Ok(new MemberHistoryResponse(
        [
            .. details.History.Select(h =>
                MemberDtoMapper.ToResponse(h, details.HistoryActorNames)),
        ]));
    }

    private static async Task<IResult> GetEditFormAsync(
        int id,
        IMemberDirectoryService directory,
        CancellationToken ct)
    {
        var form = await directory.GetEditFormAsync(id, actorIsBoard: true, ct);
        if (form is null)
        {
            return ApiResults.NotFound(MemberErrorCodes.NotFound);
        }

        return Results.Ok(new MemberEditFormResponse(
            MemberDtoMapper.ToResponse(form.Member),
            form.CanEditEmail,
            form.Today,
            MemberDtoMapper.ToResponse(form.MonthlyFeeTypes)));
    }

    private static async Task<IResult> UpdateAsync(
        int id,
        MemberInput input,
        HttpContext http,
        IMemberDirectoryService directory,
        IMemberEnrollmentService enrollment,
        ICurrentMember current,
        IAuditLog audit,
        CancellationToken ct)
    {
        var form = await directory.GetEditFormAsync(id, actorIsBoard: true, ct);
        if (form is null)
        {
            return ApiResults.NotFound(MemberErrorCodes.NotFound);
        }

        if (ValidateInput(input) is { } invalid)
        {
            return invalid;
        }

        var emailChanged = !string.Equals(
            form.Member.Email, input.ToMember().Email, StringComparison.Ordinal);

        try
        {
            await enrollment.UpdateRegistrationAsync(
                new MemberUpdateCommand(
                    id,
                    input.ToMember(),
                    input.SendInvitation,
                    ActorIsBoard: true,
                    ByMemberId: current.MemberId),
                ct);
        }
        catch (MemberValidationException exception)
        {
            return MembersResults.FromValidation(exception);
        }

        // La edición completa también puede cambiar el email. Si la ficha
        // tiene cargo, queda registrado igual que el cambio aislado.
        if (emailChanged && (await directory.GetDetailsAsync(id, ct))?.HasBoardRole == true)
        {
            await audit.RecordAsync(
                new AuditRecord(
                    AuditActions.MembersChangeEmail,
                    current.MemberId,
                    AuditActor.Roles(http),
                    "member",
                    id.ToString(CultureInfo.InvariantCulture)),
                ct);
        }

        var summary = await directory.GetMemberAsync(id, ct);
        return summary is null
            ? ApiResults.NotFound(MemberErrorCodes.NotFound)
            : Results.Ok(MemberDtoMapper.ToResponse(summary));
    }

    // Cambia solo el email. Para una ficha con cargo vale cualquier miembro
    // de la Junta; para un socio sin cargo, solo Secretaria o Admin (el
    // resto lo cambia con la edicion normal). El servicio revalida la regla,
    // la unicidad y renueva la sesion y los enlaces pendientes.
    private static async Task<IResult> ChangeEmailAsync(
        int id,
        MemberEmailRequest request,
        HttpContext http,
        IMemberDirectoryService directory,
        IMemberRegistryService registry,
        ICurrentMember current,
        IAuditLog audit,
        CancellationToken ct)
    {
        var details = await directory.GetDetailsAsync(id, ct);
        if (details is null)
        {
            return ApiResults.NotFound(MemberErrorCodes.NotFound);
        }

        var isSecretaryOrAdmin = current.IsInRole(AppRole.Secretary)
            || current.IsInRole(AppRole.Admin);
        if (!details.HasBoardRole && !isSecretaryOrAdmin)
        {
            return ApiResults.Forbidden(ApiErrorCodes.AuthForbidden);
        }

        var actorId = current.MemberId;
        if (actorId is null)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        try
        {
            await registry.ChangeEmailAsync(
                id, request.Email, actorId.Value, actorIsBoard: true, ct);
        }
        catch (MemberValidationException exception)
        {
            return MembersResults.FromValidation(exception);
        }

        await audit.RecordAsync(
            new AuditRecord(
                AuditActions.MembersChangeEmail,
                actorId,
                AuditActor.Roles(http),
                "member",
                id.ToString(CultureInfo.InvariantCulture)),
            ct);

        return Results.NoContent();
    }

    private static async Task<IResult> GetLeaveFormAsync(
        int id,
        [FromQuery] DateOnly? leftOn,
        IMemberDirectoryService directory,
        CancellationToken ct)
    {
        var form = await directory.GetLeaveFormAsync(id, leftOn, ct);
        if (form is null)
        {
            return ApiResults.NotFound(MemberErrorCodes.NotFound);
        }

        return Results.Ok(new MemberLeaveFormResponse(
            MemberDtoMapper.ToResponse(form.Member),
            form.DefaultLeftOn,
            form.ChargesToCancel));
    }

    private static async Task<IResult> LeaveAsync(
        int id,
        MemberLeaveRequest request,
        IMemberDirectoryService directory,
        IMemberRegistryService registry,
        CancellationToken ct)
    {
        if (await directory.GetMemberAsync(id, ct) is null)
        {
            return ApiResults.NotFound(MemberErrorCodes.NotFound);
        }

        if (ValidateLeave(request) is { } invalid)
        {
            return invalid;
        }

        MemberRuleCode? code;
        try
        {
            code = await registry.LeaveAsync(
                new MemberLeaveCommand(id, request.LeftOn!.Value, request.LeaveReason!.Value),
                ct);
        }
        catch (MemberValidationException exception)
        {
            return MembersResults.FromValidation(exception);
        }

        return MembersResults.FromLeaveResult(code) ?? Results.NoContent();
    }

    private static async Task<IResult> UpdateLeaveAsync(
        int id,
        MemberLeaveRequest request,
        IMemberDirectoryService directory,
        IMemberRegistryService registry,
        CancellationToken ct)
    {
        // La pagina de correccion solo existe para socios de baja.
        var member = await directory.GetMemberAsync(id, ct);
        if (member is null || member.IsActive)
        {
            return ApiResults.NotFound(MemberErrorCodes.NotFound);
        }

        if (ValidateLeave(request) is { } invalid)
        {
            return invalid;
        }

        try
        {
            await registry.UpdateLeaveAsync(
                new MemberLeaveUpdateCommand(
                    id, request.LeftOn!.Value, request.LeaveReason!.Value),
                ct);
        }
        catch (MemberValidationException exception)
        {
            return MembersResults.FromValidation(exception);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> GetRejoinFormAsync(
        int id,
        IMemberDirectoryService directory,
        CancellationToken ct)
    {
        var form = await directory.GetRejoinFormAsync(id, ct);
        if (form is null)
        {
            return ApiResults.NotFound(MemberErrorCodes.NotFound);
        }

        return Results.Ok(new MemberRejoinFormResponse(
            MemberDtoMapper.ToResponse(form.Member),
            form.Today));
    }

    private static async Task<IResult> RejoinAsync(
        int id,
        MemberRejoinRequest request,
        IMemberDirectoryService directory,
        IMemberRegistryService registry,
        CancellationToken ct)
    {
        if (await directory.GetMemberAsync(id, ct) is null)
        {
            return ApiResults.NotFound(MemberErrorCodes.NotFound);
        }

        if (request.JoinedOn is null)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["joinedOn"] = ["required"],
            });
        }

        try
        {
            await registry.RejoinAsync(
                new MemberRejoinCommand(id, request.JoinedOn.Value), ct);
        }
        catch (MemberValidationException exception)
        {
            return MembersResults.FromValidation(exception);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> InviteAsync(
        int id,
        IMemberInvitationService invitations,
        CancellationToken ct)
    {
        var sent = await invitations.InviteAsync(id, ct);
        return Results.Ok(new MemberInvitationResponse(sent));
    }

    private static async Task<IResult> InviteNeverLoggedInAsync(
        IMemberInvitationService invitations,
        CancellationToken ct)
    {
        var sent = await invitations.InviteNeverLoggedInAsync(ct);
        return Results.Ok(new MemberInvitationsResponse(sent));
    }

    private static async Task<IResult> ConvertToSystemAccountAsync(
        int id,
        IMemberRegistryService registry,
        CancellationToken ct)
    {
        var error = await registry.ConvertToSystemAccountAsync(id, ct);
        return MembersResults.FromConvertResult(error) ?? Results.NoContent();
    }

    private static async Task<IResult> AnonymizeAsync(
        int id,
        MemberAnonymizeRequest request,
        HttpContext http,
        IMemberAnonymizer anonymizer,
        ICurrentMember current,
        IAuditLog audit,
        CancellationToken ct)
    {
        // Cualquier cargo de la Junta puede anonimizar (politica Board).
        var actorId = current.MemberId;
        if (actorId is null)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        if (string.IsNullOrWhiteSpace(request.Confirmation))
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["confirmation"] = ["required"],
            });
        }

        await anonymizer.AnonymizeAsync(
            new MemberAnonymizationCommand(
                id, actorId.Value, request.AtMemberRequest, request.Confirmation),
            ct);

        // La anonimizacion la puede hacer cualquier cargo: se registra aqui
        // para que quede constancia, no solo cuando la hace el Admin.
        await audit.RecordAsync(
            new AuditRecord(
                AuditActions.MembersAnonymize,
                actorId,
                AuditActor.Roles(http),
                "member",
                id.ToString(CultureInfo.InvariantCulture)),
            ct);

        return Results.NoContent();
    }

    private static async Task<IResult> PreviewImportAsync(
        HttpRequest http,
        IMemoryCache cache,
        IMemberRegistryService registry,
        CancellationToken ct)
    {
        // El cuerpo se mira antes de leerlo: una peticion enorme no llega a
        // construir el formulario.
        if (http.ContentLength > MaxImportRequestBytes)
        {
            return ApiResults.Problem(
                StatusCodes.Status413PayloadTooLarge, MemberErrorCodes.RequestTooLarge);
        }

        if (!http.HasFormContentType)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["file"] = ["required"],
            });
        }

        IFormCollection form;
        try
        {
            form = await http.ReadFormAsync(ct);
        }
        catch (BadHttpRequestException ex)
            when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return ApiResults.Problem(
                StatusCodes.Status413PayloadTooLarge, MemberErrorCodes.RequestTooLarge);
        }
        catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException)
        {
            return ApiResults.Problem(
                StatusCodes.Status400BadRequest, ApiErrorCodes.RequestInvalid);
        }

        var file = form.Files.GetFile("file");
        if (file is null || file.Length == 0)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["file"] = ["required"],
            });
        }

        if (file.Length > MaxImportBytes)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["file"] = ["too_large"],
            });
        }

        byte[] bytes;
        using (var stream = new MemoryStream())
        {
            await file.CopyToAsync(stream, ct);
            bytes = stream.ToArray();
        }

        string content;
        try
        {
            content = MemberCsvParser.Decode(bytes);
        }
        catch (Exception exception) when (exception is DecoderFallbackException or ArgumentException)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["file"] = ["invalid_headers"],
            });
        }

        MemberImportPreview preview;
        try
        {
            preview = await registry.PreviewImportAsync(content, ct);
        }
        catch (MemberValidationException exception)
        {
            return MembersResults.FromValidation(exception);
        }

        // El preview se queda en el servidor: el cliente solo lleva el token
        // y la confirmacion vuelve a validar la unicidad en el servicio.
        var token = Guid.NewGuid().ToString("N");
        cache.Set(CacheKey(token), preview, ImportPreviewLifetime);

        return Results.Ok(new MemberImportPreviewResponse(
            [.. preview.ValidRows.Select(r => new MemberImportValidRowResponse(
                r.LineNumber,
                r.MemberNumber,
                r.FirstName,
                r.LastName,
                r.Email,
                r.Alias))],
            [.. preview.ErrorRows.Select(r => new MemberImportErrorRowResponse(
                r.LineNumber,
                r.Values,
                [.. r.Violations.Select(v => new MemberImportViolationResponse(
                    MembersResults.FieldKey(v.Field),
                    MembersResults.Code(v.Code)))]))],
            preview.IgnoredColumns,
            token));
    }

    private static async Task<IResult> CommitImportAsync(
        string token,
        IMemoryCache cache,
        IMemberRegistryService registry,
        CancellationToken ct)
    {
        if (!cache.TryGetValue<MemberImportPreview>(CacheKey(token), out var preview)
            || preview is null)
        {
            return ApiResults.Conflict(MemberErrorCodes.ImportExpired);
        }

        cache.Remove(CacheKey(token));

        int imported;
        try
        {
            imported = await registry.CommitImportAsync(preview, ct);
        }
        catch (MemberValidationException exception)
        {
            return MembersResults.FromValidation(exception);
        }

        return Results.Ok(new MemberImportCommitResponse(imported, preview.ErrorRows.Count));
    }

    // La fecha de alta es la unica forma que el servicio no revalida (una
    // fecha por defecto es valida para MemberRules).
    private static IResult? ValidateInput(MemberInput input) =>
        input.JoinedOn == default
            ? ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["joinedOn"] = ["required"],
            })
            : null;

    private static IResult? ValidateLeave(MemberLeaveRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.LeftOn is null)
        {
            errors["leftOn"] = ["required"];
        }

        if (request.LeaveReason is null)
        {
            errors["leaveReason"] = ["required"];
        }

        return errors.Count == 0 ? null : ApiResults.Validation(errors);
    }

    private static string CacheKey(string token) => $"MemberImportApi:{token}";
}
