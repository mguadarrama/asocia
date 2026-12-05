using System.ComponentModel.DataAnnotations;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Ledger;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Privacy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace Asocia.Web.Api.Settings;

// Endpoints del modulo de ajustes. MapSettingsApi conserva el contrato
// publico de la tarea 200 (lo registra ApiModule); los endpoints de
// administracion se registran desde SettingsModule.MapSettings con
// MapSettingsAdminApi.
public static class SettingsEndpoints
{
    // El logo tiene 1 MiB (AssociationLogo.MaxBytes); la peticion entera
    // lleva margen para el multipart pero se corta antes de leerla.
    private const long MaxLogoRequestBytes = 2 * 1024 * 1024;

    public static RouteGroupBuilder MapSettingsApi(this RouteGroupBuilder api)
    {
        api.WithApiExceptionTranslator<SettingsExceptionTranslator>();

        api.MapGet("/settings/public", GetPublicSettingsAsync)
            .AllowAnonymous()
            .WithName("SettingsPublicGet")
            .WithTags("Settings")
            .Produces<PublicSettingsResponse>(StatusCodes.Status200OK);

        // Aviso de privacidad publico: tiene que poder leerlo cualquiera
        // antes de darse de alta. El texto por defecto se compone en el
        // idioma de la peticion (el proveedor de cultura de la query).
        api.MapGet("/privacy-notice", GetPrivacyNoticeAsync)
            .AllowAnonymous()
            .WithName("PrivacyNoticeGet")
            .WithTags("Settings")
            .Produces<PublicPrivacyNoticeResponse>(StatusCodes.Status200OK);

        return api;
    }

    public static RouteGroupBuilder MapSettingsAdminApi(this RouteGroupBuilder api)
    {
        api.WithApiExceptionTranslator<SettingsExceptionTranslator>();

        api.MapGet("/settings", GetSettingsAsync)
            .RequireAuthorization(Policies.SettingsRead)
            .WithName("SettingsGet")
            .WithTags("Settings")
            .Produces<SettingsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapPut("/settings", UpdateSettingsAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("SettingsUpdate")
            .WithTags("Settings")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        // React muestra el logo en la cabecera antes de que haya sesion:
        // mismo contenido y misma cache que la ruta /settings/logo.
        api.MapGet("/settings/logo", AssociationLogoEndpoint.GetAsync)
            .AllowAnonymous()
            .WithName("SettingsLogoGet")
            .WithTags("Settings")
            .Produces(StatusCodes.Status200OK, contentType: AssociationLogo.PngContentType)
            .Produces(StatusCodes.Status200OK, contentType: AssociationLogo.JpegContentType)
            .Produces(StatusCodes.Status200OK, contentType: AssociationLogo.SvgContentType)
            .Produces(StatusCodes.Status304NotModified)
            .Produces(StatusCodes.Status404NotFound);

        api.MapPut("/settings/logo", UploadLogoAsync)
            .RequireAuthorization(Policies.Admin)
            .WithMetadata(new RequestSizeLimitAttribute(MaxLogoRequestBytes))
            .WithName("SettingsLogoUpload")
            .WithTags("Settings")
            .Accepts<LogoUploadRequest>("multipart/form-data")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge);

        // Estado del buzon de justificantes (tarea 257): una linea en Ajustes
        // para el Admin. No hay datos del correo, solo estado y horas.
        api.MapGet("/settings/inbox", GetInboxStatusAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("SettingsInboxStatus")
            .WithTags("Settings")
            .Produces<InboxStatusResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapRolesApi();
        api.MapPrivacyApi();

        return api;
    }

    private static async Task<IResult> GetPublicSettingsAsync(
        IAssociationSettingsProvider settings,
        CancellationToken ct)
    {
        var association = await settings.GetAsync(ct);
        var culture = string.Equals(association.DefaultCulture, "ca", StringComparison.Ordinal)
            ? AssociationCulture.ca
            : AssociationCulture.es;

        return Results.Ok(
            new PublicSettingsResponse(
                association.Name,
                association.ShortName,
                culture,
                !string.IsNullOrEmpty(association.LogoFileName)));
    }

    // `culture` solo documenta la opcion en OpenAPI: RequestLocalization ya
    // aplica la cultura de la query antes de llegar aqui.
    private static async Task<IResult> GetPrivacyNoticeAsync(
        string? culture,
        IAssociationSettingsProvider settings,
        IStringLocalizer<PrivacyText> text,
        CancellationToken ct)
    {
        _ = culture;
        var association = await settings.GetAsync(ct);
        var notice = PrivacyNoticeText.Resolve(association, text);

        return Results.Ok(new PublicPrivacyNoticeResponse(
            association.Name,
            association.ContactEmail,
            PrivacyNoticeText.SplitParagraphs(notice)));
    }

    private static IResult GetInboxStatusAsync(
        IOptions<InboxOptions> options,
        InboxStatusStore status)
    {
        var snapshot = status.Snapshot(options.Value.IsEnabled);
        return Results.Ok(new InboxStatusResponse(
            snapshot.Enabled,
            snapshot.State,
            snapshot.LastReadAtUtc,
            snapshot.LastErrorCode,
            snapshot.LastErrorAtUtc));
    }

    private static async Task<IResult> GetSettingsAsync(
        IAssociationSettingsService settings,
        CancellationToken ct)
    {
        var details = await settings.GetAsync(ct);
        return Results.Ok(SettingsMapper.ToResponse(details));
    }

    private static async Task<IResult> UpdateSettingsAsync(
        SettingsUpdateRequest request,
        IAssociationSettingsService settings,
        CancellationToken ct)
    {
        if (ValidateSettings(request) is { } invalid)
        {
            return invalid;
        }

        await settings.SaveAsync(
            new AssociationSettingsUpdateCommand(
                request.Name,
                request.ShortName,
                request.TaxId,
                request.ContactEmail,
                request.DefaultCulture,
                request.TimeZoneId,
                request.AnonymizeAfterYears,
                Logo: null,
                EntityKind: request.EntityKind,
                PublicHomeEnabled: request.PublicHomeEnabled,
                PublicPresentationEs: request.PublicPresentationEs,
                PublicPresentationCa: request.PublicPresentationCa,
                PublicPhone: request.PublicPhone,
                PublicAddress: request.PublicAddress),
            ct);

        return Results.NoContent();
    }

    private static async Task<IResult> UploadLogoAsync(
        HttpRequest http,
        IAssociationSettingsService settings,
        CancellationToken ct)
    {
        // Se lee el formulario a mano en lugar de enlazar [FromForm] para no
        // añadir la metadata de antiforgery de Minimal APIs: el grupo de
        // /api/v1 ya valida el token con su filtro y la app no monta
        // UseAntiforgery.
        if (http.ContentLength > MaxLogoRequestBytes)
        {
            return ApiResults.Problem(
                StatusCodes.Status413PayloadTooLarge, SettingsErrorCodes.RequestTooLarge);
        }

        if (!http.HasFormContentType)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["logo"] = ["required"],
            });
        }

        var form = await ReadFormAsync(http, ct);
        if (form is null)
        {
            return ApiResults.Problem(
                StatusCodes.Status400BadRequest, ApiErrorCodes.RequestInvalid);
        }

        var file = form.Files.GetFile("logo");
        if (file is null || file.Length == 0)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["logo"] = ["required"],
            });
        }

        if (file.Length > AssociationLogo.MaxBytes)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["logo"] = ["max_size"],
            });
        }

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        var content = buffer.ToArray();
        if (AssociationLogo.DetectContentType(file.FileName, content) is null)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["logo"] = ["invalid_type"],
            });
        }

        await settings.SaveLogoAsync(
            new AssociationLogoUpload(content, file.FileName), ct);

        return Results.NoContent();
    }

    // Un multipart mal formado (o demasiado grande para el lector de
    // formularios) es una petición inválida, no un 500. El resto de errores
    // de tamaño los valida AssociationLogo, como la página.
    private static async Task<IFormCollection?> ReadFormAsync(
        HttpRequest http, CancellationToken ct)
    {
        try
        {
            return await http.ReadFormAsync(ct);
        }
        catch (InvalidDataException)
        {
            return null;
        }
        catch (BadHttpRequestException ex)
            when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            // El traductor de Ajustes lo convierte en 413 request.too_large.
            throw;
        }
        catch (BadHttpRequestException)
        {
            return null;
        }
    }

    // Mismas comprobaciones de forma que AssociationModel.ValidateInput y
    // los mismos codigos por campo que usa la API. El servicio las repite
    // antes de guardar: el POST se puede manipular.
    private static IResult? ValidateSettings(SettingsUpdateRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        var name = request.Name?.Trim() ?? "";
        if (name.Length == 0)
        {
            errors["name"] = ["required"];
        }
        else if (name.Length > 200)
        {
            errors["name"] = ["max_length"];
        }

        if ((request.ShortName?.Trim().Length ?? 0) > 50)
        {
            errors["shortName"] = ["max_length"];
        }

        if ((request.TaxId?.Trim().Length ?? 0) > 20)
        {
            errors["taxId"] = ["max_length"];
        }

        var email = request.ContactEmail?.Trim();
        if (!string.IsNullOrEmpty(email))
        {
            if (email.Length > 200)
            {
                errors["contactEmail"] = ["max_length"];
            }
            else if (!new EmailAddressAttribute().IsValid(email))
            {
                errors["contactEmail"] = ["email"];
            }
        }

        if (request.DefaultCulture is not ("es" or "ca"))
        {
            errors["defaultCulture"] = ["culture"];
        }

        if (request.EntityKind is { } entityKind && !Enum.IsDefined(entityKind))
        {
            errors["entityKind"] = ["invalid"];
        }

        if (!AssociationTimeZones.Contains(request.TimeZoneId))
        {
            errors["timeZoneId"] = ["time_zone"];
        }

        if (request.AnonymizeAfterYears is { } years && years is < 1 or > 100)
        {
            errors["anonymizeAfterYears"] = ["range"];
        }

        if ((request.PublicPresentationEs?.Trim().Length ?? 0)
            > PublicHomeRules.PresentationMaxLength)
        {
            errors["publicPresentationEs"] = ["max_length"];
        }

        if ((request.PublicPresentationCa?.Trim().Length ?? 0)
            > PublicHomeRules.PresentationMaxLength)
        {
            errors["publicPresentationCa"] = ["max_length"];
        }

        if ((request.PublicPhone?.Trim().Length ?? 0) > PublicHomeRules.PhoneMaxLength)
        {
            errors["publicPhone"] = ["max_length"];
        }

        if ((request.PublicAddress?.Trim().Length ?? 0) > PublicHomeRules.AddressMaxLength)
        {
            errors["publicAddress"] = ["max_length"];
        }

        return errors.Count == 0 ? null : ApiResults.Validation(errors);
    }
}
