using Asocia.Core.Members;

namespace Asocia.Web.Api.Auth;

// Contrato de /api/v1/auth y /api/v1/me. Son DTOs de la API, no entidades
// de EF: si el modelo cambia, el contrato se toca aqui a proposito.
public sealed record CsrfResponse(string Token);

public sealed record LoginLinkRequest(string Email);

public sealed record VerifyRequest(string Token);

// roles viaja como texto ("Treasurer", "Secretary", "President", "Admin"):
// la API serializa los enums como cadena y el cliente TypeScript lo ve como
// una union de valores.
public sealed record MeResponse(
    int MemberId,
    string DisplayName,
    string Email,
    IReadOnlyList<AppRole> Roles,
    bool IsSystemAccount);
