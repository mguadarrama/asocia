using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Web.Api;

// Cada modulo traduce sus propias excepciones de dominio a un error HTTP
// con codigo, sin que la base de la API tenga que conocerlas. El traductor
// se asocia al grupo de rutas del modulo con WithApiExceptionTranslator<T>()
// y el middleware solo prueba los del endpoint que ha fallado: la misma
// excepcion puede dar un codigo distinto en cada modulo.
public interface IApiExceptionTranslator
{
    ApiProblem? Translate(Exception exception);
}

// Metadatos que llevan los endpoints del modulo. Guardan el tipo del
// traductor (no la instancia) para resolverlo del contenedor en cada
// peticion, igual que el resto de servicios.
public sealed class ApiExceptionTranslatorMetadata(Type translatorType)
{
    public Type TranslatorType { get; } = translatorType;
}

// Resuelve la traduccion de una excepcion con los traductores del endpoint
// actual, en orden. Si ninguno la reconoce, las peticiones mal formadas
// acaban en 400 request.invalid y cualquier otra cosa en 500 internal.error,
// sin detalles internos.
public sealed class ApiExceptionTranslatorRegistry
{
    public ApiProblem Translate(Exception exception, Endpoint? endpoint, IServiceProvider services)
    {
        if (endpoint is not null)
        {
            foreach (var metadata in endpoint.Metadata.GetOrderedMetadata<ApiExceptionTranslatorMetadata>())
            {
                var translator = (IApiExceptionTranslator)services.GetRequiredService(
                    metadata.TranslatorType);
                var problem = translator.Translate(exception);
                if (problem is not null)
                {
                    return problem;
                }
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
    // Registra el traductor como singleton y tambien por su tipo concreto,
    // para que el middleware lo resuelva desde los metadatos del endpoint.
    public static IServiceCollection AddApiExceptionTranslator<TTranslator>(this IServiceCollection services)
        where TTranslator : class, IApiExceptionTranslator
    {
        services.AddSingleton<TTranslator>();
        services.AddSingleton<IApiExceptionTranslator>(provider =>
            provider.GetRequiredService<TTranslator>());
        return services;
    }

    // Asocia el traductor a todas las rutas del grupo. Si se llama varias
    // veces, se prueban en el orden en que se anaden.
    public static IEndpointConventionBuilder WithApiExceptionTranslator<TTranslator>(
        this IEndpointConventionBuilder builder)
        where TTranslator : class, IApiExceptionTranslator
    {
        builder.WithMetadata(new ApiExceptionTranslatorMetadata(typeof(TTranslator)));
        return builder;
    }
}
