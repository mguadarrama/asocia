using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Asocia.Tests.Api;

// El documento OpenAPI es un contrato compartido con la tarea 201 (cliente
// React). Este test falla si la API cambia y no se regenera el fichero.
public sealed class ApiOpenApiTests
{
    private const string UpdateVariable = "ASOCIA_UPDATE_OPENAPI";

    [Fact]
    public async Task OpenApiDocument_MatchesCommittedContract()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var served = Normalize(await response.Content.ReadAsStringAsync());

        var path = Path.Combine(
            FindRepositoryRoot(), "src", "Asocia.Client", "openapi", "v1.json");
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, served + "\n", new UTF8Encoding(false));
            return;
        }

        Assert.True(
            File.Exists(path),
            $"Falta {path}. Regeneralo con {UpdateVariable}=1 dotnet test.");
        Assert.Equal(Normalize(await File.ReadAllTextAsync(path)), served);
    }

    [Fact]
    public async Task OpenApiDocument_ContainsOnlyApiEndpoints()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        var document = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        var paths = document["paths"]!.AsObject().Select(pair => pair.Key).ToList();

        Assert.Equal(
            [
                "/api/v1/auth/csrf",
                "/api/v1/auth/login-link",
                "/api/v1/auth/verify",
                "/api/v1/auth/logout",
                "/api/v1/me",
                "/api/v1/settings/public",
            ],
            paths);
    }

    private static string Normalize(string json)
    {
        var node = JsonNode.Parse(json)
            ?? throw new InvalidOperationException("El documento OpenAPI está vacío.");
        return node.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Asocia.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("No se encuentra la raíz del repositorio.");
    }
}
