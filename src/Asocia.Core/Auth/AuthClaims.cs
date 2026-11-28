using System.Security.Claims;
using Asocia.Core.Members;

namespace Asocia.Core.Auth;

// Claims propios de la cookie de sesion y construccion del principal.
public static class AuthClaims
{
    // Tipo de claim con el SecurityStamp del socio en el momento de entrar.
    public const string SecurityStamp = "asocia:security-stamp";

    public static ClaimsPrincipal CreatePrincipal(
        Member member,
        IEnumerable<AppRole> roles,
        string authenticationType)
    {
        ArgumentNullException.ThrowIfNull(member);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, member.Id.ToString()),
            new(ClaimTypes.Name, member.FullName),
            new(SecurityStamp, member.SecurityStamp),
        };
        if (member.Email is not null)
        {
            claims.Add(new Claim(ClaimTypes.Email, member.Email));
        }

        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role.ToString())));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType));
    }
}
