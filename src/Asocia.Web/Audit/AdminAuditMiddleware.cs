using Asocia.Core.Audit;
using Asocia.Core.Members;
using Asocia.Web.Api;
using Asocia.Web.Auth;
using Microsoft.AspNetCore.Routing.Patterns;

namespace Asocia.Web.Audit;

// Registra en un solo sitio cualquier escritura de /api/v1 hecha por quien
// tiene el rol Admin. Va despues de autenticacion y autorizacion, asi que
// solo ve peticiones aceptadas; guarda la plantilla de la ruta y el id del
// objetivo, nunca el cuerpo. Las acciones que ademas tienen un codigo propio
// (exportar, anonimizar, cambiar el email) las registra su endpoint.
public sealed class AdminAuditMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context, ICurrentMember current, IAuditLog audit)
    {
        var endpoint = context.GetEndpoint() as RouteEndpoint;
        var method = context.Request.Method;
        var shouldAudit = endpoint is not null
            && context.Request.Path.StartsWithSegments(ApiRoutes.Prefix)
            && !HttpMethods.IsGet(method)
            && !HttpMethods.IsHead(method)
            && !HttpMethods.IsOptions(method)
            && current.IsInRole(AppRole.Admin);

        await next(context);

        // Solo las acciones que llegaron a completarse cambian datos.
        if (!shouldAudit || context.Response.StatusCode >= 400 || endpoint is null)
        {
            return;
        }

        await audit.RecordAsync(
            new AuditRecord(
                AuditActions.AdminAction,
                AuditActor.MemberId(context),
                AuditActor.Roles(context),
                RouteTemplate(endpoint),
                TargetId(context),
                method),
            context.RequestAborted);
    }

    // /api/v1/members/{id:int} -> /members/{id}. La plantilla no lleva datos
    // de la peticion, solo el patron de la ruta.
    private static string RouteTemplate(RouteEndpoint endpoint)
    {
        var path = "/" + string.Join(
            "/",
            endpoint.RoutePattern.PathSegments.Select(segment => string.Concat(
                segment.Parts.Select(PartText))));

        return path.StartsWith(ApiRoutes.Prefix, StringComparison.OrdinalIgnoreCase)
            ? path[ApiRoutes.Prefix.Length..]
            : path;
    }

    private static string PartText(RoutePatternPart part) => part switch
    {
        RoutePatternParameterPart parameter => $"{{{parameter.Name}}}",
        RoutePatternLiteralPart literal => literal.Content,
        RoutePatternSeparatorPart separator => separator.Content,
        _ => "",
    };

    private static string? TargetId(HttpContext context)
    {
        var values = context.Request.RouteValues;

        foreach (var key in new[] { "id", "memberId" })
        {
            if (values.TryGetValue(key, out var value) && value is not null)
            {
                return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        foreach (var (key, value) in values)
        {
            if (value is not null && key.EndsWith("id", StringComparison.OrdinalIgnoreCase))
            {
                return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        return null;
    }
}
