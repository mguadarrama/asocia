using Asocia.Core.Auth;

namespace Asocia.Web.Api.Auth;

internal static class MeMapper
{
    public static MeResponse ToResponse(SignedInMember signedIn) =>
        new(
            signedIn.Member.Id,
            signedIn.Member.FullName,
            signedIn.Member.Email ?? "",
            signedIn.Roles,
            signedIn.Member.IsSystemAccount);
}
