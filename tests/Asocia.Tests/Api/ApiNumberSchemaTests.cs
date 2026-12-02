using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api;

// El contrato OpenAPI tiene que describir los numeros como numeros. Si un
// DTO los declara con NumberHandling.AllowReadingFromString (el defecto de
// ASP.NET Core), el documento los marca como ["integer","string"] y el
// cliente TypeScript acaba con `string | number` en ids e importes.
public sealed class ApiNumberSchemaTests
{
    [Fact]
    public async Task OpenApiDocument_HasNoNumericSchemaThatAcceptsString()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        var document = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

        var offenders = FindNumericStringSchemas(document, "#");

        Assert.True(
            offenders.Count == 0,
            "Hay esquemas numericos que admiten texto en OpenAPI:" +
            Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    // Comprueba el mapeo del dinero y las fechas con el mismo pipeline de
    // OpenAPI que usa la API. El endpoint vive solo en este test: no se
    // anade codigo de prueba a produccion.
    [Fact]
    public async Task OpenApiDocument_DecimalIsNumberAndDateOnlyIsDate()
    {
        using var fixture = new ApiFixture(configureServices: services =>
            services.AddSingleton<IStartupFilter, SchemaProbeEndpointFilter>());

        var response = await fixture.Client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        var document = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

        var properties = document["components"]!["schemas"]![nameof(SchemaProbeResponse)]!["properties"]!;
        var amount = properties["amount"]!;
        Assert.Equal("number", amount["type"]!.GetValue<string>());
        Assert.Null(amount["pattern"]);

        var dueDate = properties["dueDate"]!;
        Assert.Equal("string", dueDate["type"]!.GetValue<string>());
        Assert.Equal("date", dueDate["format"]!.GetValue<string>());
        Assert.Null(dueDate["pattern"]);
    }

    // Un endpoint de test basta para que el generador incluya el DTO en
    // components.schemas con los tipos reales (decimal y DateOnly).
    private sealed record SchemaProbeResponse(decimal Amount, DateOnly DueDate);

    private sealed class SchemaProbeEndpointFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseEndpoints(endpoints =>
                endpoints.MapGet(
                        "/api/v1/__test/numeric-schema",
                        () => Results.Ok(new SchemaProbeResponse(12.5m, new DateOnly(2026, 1, 15))))
                    .WithName("NumericSchemaProbe")
                    .WithTags("Tests")
                    .Produces<SchemaProbeResponse>());
        };
    }

    // Recorre todos los esquemas del documento (incluidos los anidados en
    // properties, items, additionalProperties, allOf/oneOf/anyOf...) y
    // devuelve los que declaran un tipo numerico que tambien acepta texto.
    private static List<string> FindNumericStringSchemas(JsonNode? node, string path)
    {
        var offenders = new List<string>();
        switch (node)
        {
            case JsonObject schema:
                var type = schema["type"];
                if (type is JsonArray types)
                {
                    var names = types
                        .Select(item => item?.GetValue<string>())
                        .Where(name => name is not null)
                        .ToList();
                    if (names.Contains("string")
                        && (names.Contains("integer") || names.Contains("number")))
                    {
                        offenders.Add($"{path}: {schema.ToJsonString()}");
                    }
                }

                foreach (var (name, value) in schema)
                {
                    offenders.AddRange(FindNumericStringSchemas(value, $"{path}/{name}"));
                }

                break;
            case JsonArray items:
                for (var i = 0; i < items.Count; i++)
                {
                    offenders.AddRange(FindNumericStringSchemas(items[i], $"{path}/{i}"));
                }

                break;
        }

        return offenders;
    }
}
