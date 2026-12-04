using System.Text.Json.Serialization;
using Asocia.Core.Home;
using Asocia.Infrastructure.Home;
using Asocia.Web.Api;
using Asocia.Web.Api.Auth;
using Asocia.Web.Api.Home;
using Asocia.Web.Audit;
using Asocia.Web.Api.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace Asocia.Web.Modules;

// Base de la API /api/v1: OpenAPI, ProblemDetails con codigo, JSON,
// antiforgery por cabecera, autorizacion sin redirecciones y alojamiento
// de la app de React en /app. Los modulos solo anaden sus endpoints.
public static class ApiModule
{
    // Ruta del documento OpenAPI. El test de contrato y el cliente
    // TypeScript generado dependen de ella: no cambiar sin actualizar
    // docs/agentes/api.md y src/Asocia.Client/openapi/v1.json.
    public const string OpenApiDocumentName = "v1";
    public const string OpenApiPath = "/openapi/v1.json";

    public static IServiceCollection AddApi(this IServiceCollection services)
    {
        // ProblemDetails comun. El middleware propio de Api se encarga de
        // /api; AddProblemDetails deja el servicio y cubre el resto.
        services.AddProblemDetails();

        // Antiforgery por cabecera: React manda X-XSRF-TOKEN en cada
        // peticion que cambia datos.
        services.AddAntiforgery(options => options.HeaderName = "X-XSRF-TOKEN");

        // Los enums de los DTOs viajan como texto ("Treasurer", "es"...).
        // NumberHandling.Strict: los numeros no se leen desde texto. Sin esto,
        // ASP.NET Core marca cada entero como ["integer","string"] con
        // "pattern" en OpenAPI y el cliente TypeScript acaba con
        // `string | number` en ids e importes (tarea 203).
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
            options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
        });

        services.AddOpenApi(OpenApiDocumentName, options =>
        {
            // El documento es solo de la API: React y el cliente generado
            // son los unicos consumidores del contrato.
            options.ShouldInclude = description =>
                description.RelativePath?.StartsWith("api/", StringComparison.OrdinalIgnoreCase) == true;
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info = new OpenApiInfo { Title = "Asocia API", Version = "1" };

                // Sin "servers": la URL cambia en cada instalacion y en los
                // tests. El cliente generado usa rutas relativas.
                document.Servers?.Clear();
                return Task.CompletedTask;
            });

            // ProblemDetails siempre lleva "code" (y "errors" en las
            // validaciones), aunque Microsoft.AspNetCore.Mvc.ProblemDetails
            // no los declare: asi el cliente generado los conoce.
            options.AddSchemaTransformer((schema, context, _) =>
            {
                if (context.JsonTypeInfo.Type == typeof(Microsoft.AspNetCore.Mvc.ProblemDetails))
                {
                    schema.Properties ??= new Dictionary<string, IOpenApiSchema>();
                    schema.Properties["code"] = new OpenApiSchema { Type = JsonSchemaType.String };
                    schema.Properties["errors"] = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Object,
                        AdditionalProperties = new OpenApiSchema
                        {
                            Type = JsonSchemaType.Array,
                            Items = new OpenApiSchema { Type = JsonSchemaType.String },
                        },
                    };
                    schema.Required ??= new HashSet<string>();
                    schema.Required.Add("code");
                }

                return Task.CompletedTask;
            });
        });

        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ApiAuthorizationResultHandler>();
        services.AddSingleton<ApiExceptionTranslatorRegistry>();

        // El resumen de Inicio lo usa /api/v1/home/summary. Se registra aquí
        // para que Program.cs solo tenga que llamar a AddApi.
        services.AddScoped<IHomeSummaryService, HomeSummaryService>();

        // Los estaticos de /app necesitan cabeceras de cache distintas del
        // resto: el index.html no se cachea y los assets con hash si.
        services.Configure<StaticFileOptions>(options =>
            options.OnPrepareResponse = context =>
            {
                var requestPath = context.Context.Request.Path;
                if (requestPath.StartsWithSegments("/app/assets"))
                {
                    context.Context.Response.Headers.CacheControl =
                        "public,max-age=31536000,immutable";
                }
                else if (requestPath.StartsWithSegments("/app")
                    && string.Equals(context.File.Name, "index.html", StringComparison.OrdinalIgnoreCase))
                {
                    context.Context.Response.Headers.CacheControl = "no-cache";
                }
            });

        return services;
    }

    public static IEndpointRouteBuilder MapApi(this IEndpointRouteBuilder endpoints)
    {
        if (endpoints is WebApplication app)
        {
            // Dentro de la tuberia (despues de autenticacion y
            // autorizacion) para que las excepciones de los endpoints no
            // se conviertan en detalles internos.
            app.UseMiddleware<ApiExceptionMiddleware>();
            // Justo despues de las excepciones y de autorizacion: registra
            // las escrituras del Admin ya aceptadas, con su codigo de estado.
            app.UseMiddleware<AdminAuditMiddleware>();
        }

        // La app es open source: el contrato se puede leer sin sesion.
        endpoints.MapOpenApi(OpenApiPath).AllowAnonymous();

        // Registro de los endpoints de esta oleada. Cada modulo anadira
        // su propio endpoints.ApiV1().MapXxx() aqui o en su MapXxx(). Cada
        // modulo usa su propio grupo para que los traductores de excepciones
        // (metadatos del grupo) no se mezclen entre modulos.
        endpoints.ApiV1().MapAuthApi();
        endpoints.ApiV1().MapSettingsApi();
        endpoints.ApiV1().MapHomeApi();

        endpoints.MapWebApp();

        return endpoints;
    }
}
