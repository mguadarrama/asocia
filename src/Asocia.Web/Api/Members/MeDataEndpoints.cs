using System.Globalization;
using System.Text.Json;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Web.Auth;
using Microsoft.Extensions.Options;

namespace Asocia.Web.Api.Members;

// Endpoints de "Mis datos" (RGPD). La politica Member la pone el grupo de
// ApiV1; aqui se repite para dejar claro que solo necesita sesion. El id
// sale siempre de la sesion: no hay ninguna ruta con el id de otra persona.
public static class MeDataEndpoints
{
    public static RouteGroupBuilder MapMeDataApi(this RouteGroupBuilder api)
    {
        api.MapGet("/me/profile", GetProfileAsync)
            .RequireAuthorization(Policies.Member)
            .WithName("MeProfile")
            .WithTags("Me")
            .Produces<MeProfileResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        // El fichero JSON se descarga con Content-Disposition; React lo
        // enlaza directamente y no lee el cuerpo.
        api.MapGet("/me/export", ExportAsync)
            .RequireAuthorization(Policies.Member)
            .WithName("MeExport")
            .WithTags("Me")
            .Produces<MyDataExportResponse>(
                StatusCodes.Status200OK, contentType: "application/json")
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return api;
    }

    private static async Task<IResult> GetProfileAsync(
        ICurrentMember current,
        IMemberDataExportService data,
        IAssociationSettingsProvider settings,
        CancellationToken ct)
    {
        if (current.MemberId is not { } memberId)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        var profile = await data.GetProfileAsync(memberId, ct);
        if (profile is null)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        // El email de contacto de la asociacion no es un dato de la ficha,
        // pero la nota de correccion de la pantalla lo necesita.
        var association = await settings.GetAsync(ct);
        return Results.Ok(
            MeDataMapper.ToProfileResponse(profile, association.ContactEmail));
    }

    private static async Task<IResult> ExportAsync(
        ICurrentMember current,
        IMemberDataExportService data,
        IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> jsonOptions,
        CancellationToken ct)
    {
        if (current.MemberId is not { } memberId)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        var export = await data.ExportAsync(memberId, ct);
        if (export is null)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        // Se serializa con las mismas opciones que el resto de la API
        // (camelCase y enums como texto) para que el JSON sea legible.
        var bytes = JsonSerializer.SerializeToUtf8Bytes(
            MeDataMapper.ToResponse(export), jsonOptions.Value.SerializerOptions);
        var fileName = string.Create(
            CultureInfo.InvariantCulture,
            $"mis-datos-{export.GeneratedAtUtc:yyyy-MM-dd}.json");

        return Results.File(bytes, "application/json; charset=utf-8", fileName);
    }
}
