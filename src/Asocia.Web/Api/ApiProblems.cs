using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Web.Api;

// Escritura de ProblemDetails con la extension "code". Todos los errores de
// /api pasan por aqui para que el formato sea siempre el mismo:
// application/problem+json con status, title (ingles tecnico) y code.
public static class ApiProblems
{
    public static ProblemDetails Create(int statusCode, string code, string? detail = null)
    {
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = ReasonPhrases.GetReasonPhrase(statusCode),
        };
        problem.Extensions["code"] = code;
        if (!string.IsNullOrEmpty(detail))
        {
            problem.Detail = detail;
        }

        return problem;
    }

    public static async Task WriteAsync(HttpContext context, int statusCode, string code, string? detail = null)
    {
        context.Response.StatusCode = statusCode;
        var problems = context.RequestServices.GetRequiredService<IProblemDetailsService>();
        await problems.WriteAsync(
            new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = Create(statusCode, code, detail),
            });
    }
}
