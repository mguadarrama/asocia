using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Web.Api;

// Cada modulo traduce sus propias excepciones de dominio a un error HTTP
// con codigo, sin que la base de la API tenga que conocerlas. Se registran
// con AddApiExceptionTranslator<T>() y se prueban en orden de registro: la
// primera traduccion no nula gana.
public interface IApiExceptionTranslator
{
    ApiProblem? Translate(Exception exception);
}

// Resuelve la traduccion de una excepcion. Si ningun modulo la reconoce,
// las peticiones mal formadas acaban en 400 request.invalid y cualquier
// otra cosa en 500 internal.error, sin detalles internos.
public sealed class ApiExceptionTranslatorRegistry(IEnumerable<IApiExceptionTranslator> translators)
{
    public ApiProblem Translate(Exception exception)
    {
        foreach (var translator in translators)
        {
            var problem = translator.Translate(exception);
            if (problem is not null)
            {
                return problem;
            }
        }

        return exception switch
        {
            BadHttpRequestException => new ApiProblem(
                StatusCodes.Status400BadRequest, ApiErrorCodes.RequestInvalid),
            _ => new ApiProblem(
                StatusCodes.Status500InternalServerError, ApiErrorCodes.InternalError),
        };
    }
}

public static class ApiExceptionTranslatorExtensions
{
    public static IServiceCollection AddApiExceptionTranslator<TTranslator>(this IServiceCollection services)
        where TTranslator : class, IApiExceptionTranslator
    {
        services.AddSingleton<IApiExceptionTranslator, TTranslator>();
        return services;
    }
}
