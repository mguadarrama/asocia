using Asocia.Core.Auth;
using Asocia.Core.Members;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Members;

// IMemberInvitationLink con Auth:PublicBaseUrl. El error se registra con la
// misma categoría de log que antes de la tarea 272.
public sealed class AuthOptionsMemberInvitationLink(
    IOptions<AuthOptions> options, ILoggerFactory loggerFactory) : IMemberInvitationLink
{
    private readonly ILogger _logger =
        loggerFactory.CreateLogger("Asocia.Infrastructure.Members.MemberInvitationService");

    public string? GetBaseUrl()
    {
        var baseUrl = (options.Value.PublicBaseUrl ?? "").Trim().TrimEnd('/');
        if (baseUrl.Length == 0)
        {
            _logger.LogError("Auth:PublicBaseUrl no esta configurado; no se puede enviar la invitacion.");
            return null;
        }

        return baseUrl;
    }
}
