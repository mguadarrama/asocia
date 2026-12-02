using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;

namespace Asocia.Web.Api;

// Valida el token antiforgery de la cabecera X-XSRF-TOKEN en cualquier
// peticion que cambia datos. Se registra una vez en el grupo /api/v1, asi
// que un endpoint nuevo queda protegido sin acordarse de nada. Si falta o
// no vale, la respuesta es 400 csrf.invalid.
public sealed class ApiAntiforgeryFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var method = context.HttpContext.Request.Method;
        if (HttpMethods.IsGet(method)
            || HttpMethods.IsHead(method)
            || HttpMethods.IsOptions(method)
            || HttpMethods.IsTrace(method))
        {
            return await next(context);
        }

        try
        {
            await antiforgery.ValidateRequestAsync(context.HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            return ApiResults.Problem(
                StatusCodes.Status400BadRequest, ApiErrorCodes.CsrfInvalid);
        }

        return await next(context);
    }
}
