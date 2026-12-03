using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Asocia.Web.Api;

// Convierte en ProblemDetails cualquier excepcion no controlada de /api.
// El detalle interno solo va al log (y solo en desarrollo se registra la
// traza completa); la respuesta nunca lo incluye. Lo que no sea /api sigue
// su camino: las paginas Razor no cambian.
public sealed class ApiExceptionMiddleware(RequestDelegate next, ILogger<ApiExceptionMiddleware> logger)
{
    public async Task InvokeAsync(
        HttpContext context,
        ApiExceptionTranslatorRegistry translators,
        IHostEnvironment environment)
    {
        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        try
        {
            await next(context);
        }
        catch (Exception exception) when (
            !context.RequestAborted.IsCancellationRequested
            && exception is not OperationCanceledException)
        {
            if (context.Response.HasStarted)
            {
                throw;
            }

            var problem = translators.Translate(
                exception, context.GetEndpoint(), context.RequestServices);
            if (problem.StatusCode >= StatusCodes.Status500InternalServerError)
            {
                logger.LogError(exception, "Error no controlado en la API ({Path}).", context.Request.Path);
            }
            else
            {
                logger.LogInformation(
                    "Peticion a la API rechazada con {Code} ({Path}).",
                    problem.Code,
                    context.Request.Path);
                if (environment.IsDevelopment())
                {
                    logger.LogDebug(exception, "Detalle de la peticion rechazada.");
                }
            }

            await ApiProblems.WriteAsync(context, problem.StatusCode, problem.Code, problem.Detail);
        }
    }
}
