using Asocia.Core.Members;
using Asocia.Core.Settings;

namespace Asocia.Web.Api.Settings;

// Socios con cargos y cuentas tecnicas. Los permisos son los mismos de la
// pagina Ajustes → Roles: solo un administrador.
public sealed record RolesResponse(
    IReadOnlyList<RoleHolderResponse> Members,
    IReadOnlyList<SystemAccountResponse> SystemAccounts);

public sealed record RoleHolderResponse(
    int MemberId,
    int? MemberNumber,
    string FullName,
    string? Email,
    bool Treasurer,
    bool Secretary,
    bool President,
    bool Admin);

public sealed record SystemAccountResponse(
    int MemberId,
    string FullName,
    string? Email,
    DateTime? LastLoginAtUtc,
    bool IsActive,
    bool IsSelf);

// Sustituye los cargos del socio por la lista enviada. Vacio = sin cargos.
public sealed record RolesUpdateRequest(IReadOnlyList<AppRole>? Roles);

public sealed record SystemAccountCreateRequest(string? FirstName, string? Email);

public sealed record SystemAccountCreatedResponse(int MemberId);

internal static class RolesMapper
{
    public static RolesResponse ToResponse(
        IReadOnlyList<RoleHolderRow> members,
        IReadOnlyList<SystemAccountRow> accounts) =>
        new(
            members
                .Select(row => new RoleHolderResponse(
                    row.MemberId,
                    row.MemberNumber,
                    row.FullName,
                    row.Email,
                    row.Treasurer,
                    row.Secretary,
                    row.President,
                    row.Admin))
                .ToList(),
            accounts
                .Select(row => new SystemAccountResponse(
                    row.MemberId,
                    row.FullName,
                    row.Email,
                    row.LastLoginAtUtc,
                    row.IsActive,
                    row.IsSelf))
                .ToList());
}
