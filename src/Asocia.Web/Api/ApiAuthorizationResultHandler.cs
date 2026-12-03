using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;

namespace Asocia.Web.Api;

// En /api no hay redirecciones al login. Un rechazo de autorizacion sale
// como ProblemDetails: 401 auth.required si no hay sesion y 403
// auth.forbidden si la hay pero le falta el permiso. El resto de rutas
// siguen con el comportamiento normal de la cookie (redirige al login).
public sealed class ApiAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    // No se inyecta: el servicio es este mismo y entraria en recursion.
    private readonly IAuthorizationMiddlewareResultHandler _inner = new AuthorizationMiddlewareResultHandler();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            if (authorizeResult.Challenged)
            {
                await ApiProblems.WriteAsync(
                    context, StatusCodes.Status401Unauthorized, ApiErrorCodes.AuthRequired);
                return;
            }

            if (authorizeResult.Forbidden)
            {
                await ApiProblems.WriteAsync(
                    context, StatusCodes.Status403Forbidden, ApiErrorCodes.AuthForbidden);
                return;
            }
        }

        await _inner.HandleAsync(next, context, policy, authorizeResult);
    }
}
