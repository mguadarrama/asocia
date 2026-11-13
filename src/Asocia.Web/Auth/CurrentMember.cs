using System.Security.Claims;
using Asocia.Core.Members;

namespace Asocia.Web.Auth;

public interface ICurrentMember
{
    int? MemberId { get; }

    bool IsAuthenticated { get; }

    bool IsInRole(AppRole role);
}

// Lee el MemberId del claim NameIdentifier y los roles de los claims Role.
public sealed class HttpCurrentMember(IHttpContextAccessor httpContextAccessor) : ICurrentMember
{
    public int? MemberId
    {
        get
        {
            var value = httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
            return int.TryParse(value, out var id) ? id : null;
        }
    }

    public bool IsAuthenticated =>
        httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated ?? false;

    public bool IsInRole(AppRole role) =>
        httpContextAccessor.HttpContext?.User.IsInRole(role.ToString()) ?? false;
}
