using System.Net;
using System.Text.Json;
using Asocia.Core.Fees;
using Asocia.Core.Members;

namespace Asocia.Tests.Api.Fees;

// Endpoints de /api/v1/fee-types. Los datos son inventados.
public sealed class FeeTypesApiTests
{
    [Fact]
    public async Task List_ReturnsActiveTypesAndMembersWithoutFee()
    {
        using var fixture = new ApiFixture();
        await fixture.AddMemberAsync(email: "socia1@example.org");
        await fixture.AddMemberAsync(email: "socia2@example.org");
        await FeesApiHelper.SeedFeeTypeAsync(fixture, name: "Cuota mensual");
        await FeesApiHelper.SeedFeeTypeAsync(
            fixture, name: "Cuota retirada", isActive: false);
        var treasurer = await fixture.AddMemberAsync(
            email: "tesorera@example.org", role: AppRole.Treasurer);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await FeesApiHelper.GetAsync(client, "/api/v1/fee-types");

        using var body = await FeesApiHelper.ReadJsonAsync(response);
        var items = body.RootElement.GetProperty("items");
        Assert.Equal(1, items.GetArrayLength());
        Assert.Equal("Cuota mensual", items[0].GetProperty("name").GetString());
        Assert.True(items[0].GetProperty("isActive").GetBoolean());
        Assert.Equal("Monthly", items[0].GetProperty("period").GetString());
        Assert.Equal(3, body.RootElement.GetProperty("activeMembersWithoutFee").GetInt32());
    }

    [Fact]
    public async Task List_ShowAll_IncludesInactiveTypes()
    {
        using var fixture = new ApiFixture();
        await FeesApiHelper.SeedFeeTypeAsync(fixture, name: "Cuota mensual");
        await FeesApiHelper.SeedFeeTypeAsync(
            fixture, name: "Cuota retirada", isActive: false);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await FeesApiHelper.GetAsync(
            client, "/api/v1/fee-types?show=all");

        using var body = await FeesApiHelper.ReadJsonAsync(response);
        Assert.Equal(2, body.RootElement.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Get_ReturnsValuesForEditing()
    {
        using var fixture = new ApiFixture();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await FeesApiHelper.GetAsync(
            client, $"/api/v1/fee-types/{feeType.Id}");

        using var body = await FeesApiHelper.ReadJsonAsync(response);
        Assert.Equal(feeType.Id, body.RootElement.GetProperty("id").GetInt32());
        Assert.Equal("Cuota mensual", body.RootElement.GetProperty("name").GetString());
        Assert.Equal("Periodic", body.RootElement.GetProperty("kind").GetString());
        Assert.Equal(60m, body.RootElement.GetProperty("defaultAmount").GetDecimal());
        Assert.Equal(10, body.RootElement.GetProperty("dueDay").GetInt32());
        Assert.Equal(5, body.RootElement.GetProperty("earlyPaymentDays").GetInt32());
    }

    [Fact]
    public async Task Get_UnknownType_ReturnsTypeNotFound()
    {
        using var fixture = new ApiFixture();
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await FeesApiHelper.GetAsync(client, "/api/v1/fee-types/9999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("fees.type_not_found", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Create_Returns201AndSavesTheType()
    {
        using var fixture = new ApiFixture();
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            "/api/v1/fee-types",
            new
            {
                name = "Cuota extraordinaria",
                kind = "Extraordinary",
                period = "None",
                defaultAmount = 25.50m,
                description = "Derrama inventada",
                dueDay = 10,
                earlyPaymentDays = 5,
            },
            csrf);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await FeesApiHelper.ReadJsonAsync(response);
        var id = body.RootElement.GetProperty("id").GetInt32();
        Assert.NotNull(response.Headers.Location);

        var created = await FeesApiHelper.FindFeeTypeAsync(fixture, id);
        Assert.NotNull(created);
        Assert.Equal("Cuota extraordinaria", created!.Name);
        Assert.Equal(25.50m, created.DefaultAmount);
    }

    [Fact]
    public async Task Create_InvalidShape_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            "/api/v1/fee-types",
            new
            {
                name = "",
                kind = "Periodic",
                period = "Monthly",
                defaultAmount = 0m,
                dueDay = 40,
                earlyPaymentDays = -1,
            },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        var errors = problem.RootElement.GetProperty("errors");
        Assert.Equal("required", errors.GetProperty("name")[0].GetString());
        Assert.Equal("positive", errors.GetProperty("defaultAmount")[0].GetString());
        Assert.Equal("due_day_range", errors.GetProperty("dueDay")[0].GetString());
        Assert.Equal(
            "early_payment_days_range",
            errors.GetProperty("earlyPaymentDays")[0].GetString());
    }

    [Fact]
    public async Task Update_ReturnsTheUpdatedType()
    {
        using var fixture = new ApiFixture();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PutAsync(
            client,
            $"/api/v1/fee-types/{feeType.Id}",
            new
            {
                name = "Cuota mensual revisada",
                kind = "Periodic",
                period = "Monthly",
                defaultAmount = 65m,
                description = "Texto inventado",
                dueDay = 12,
                earlyPaymentDays = 3,
            },
            csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await FeesApiHelper.ReadJsonAsync(response);
        Assert.Equal("Cuota mensual revisada", body.RootElement.GetProperty("name").GetString());
        Assert.Equal(65m, body.RootElement.GetProperty("defaultAmount").GetDecimal());
    }

    [Fact]
    public async Task Update_UnknownType_ReturnsTypeNotFound()
    {
        using var fixture = new ApiFixture();
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PutAsync(
            client,
            "/api/v1/fee-types/9999",
            new
            {
                name = "Cuota cualquiera",
                kind = "Periodic",
                period = "Annual",
                defaultAmount = 60m,
                dueDay = 10,
                earlyPaymentDays = 5,
            },
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("fees.type_not_found", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task ToggleActive_ChangesTheFlag()
    {
        using var fixture = new ApiFixture();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            $"/api/v1/fee-types/{feeType.Id}/toggle-active",
            body: null,
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var updated = await FeesApiHelper.FindFeeTypeAsync(fixture, feeType.Id);
        Assert.False(updated!.IsActive);
    }

    [Fact]
    public async Task Delete_RemovesTheType()
    {
        using var fixture = new ApiFixture();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.DeleteAsync(
            client, $"/api/v1/fee-types/{feeType.Id}", csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(await FeesApiHelper.FindFeeTypeAsync(fixture, feeType.Id));
    }

    [Fact]
    public async Task Delete_TypeWithCharges_Returns409TypeHasCharges()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.DeleteAsync(
            client, $"/api/v1/fee-types/{feeType.Id}", csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("fees.type_has_charges", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Assign_AssignsMonthlyTypeToActiveMembers()
    {
        using var fixture = new ApiFixture();
        await fixture.AddMemberAsync(email: "socia1@example.org");
        await fixture.AddMemberAsync(email: "socia2@example.org");
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var treasurer = await fixture.AddMemberAsync(
            email: "tesorera@example.org", role: AppRole.Treasurer);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            $"/api/v1/fee-types/{feeType.Id}/assign-to-active-members",
            body: null,
            csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await FeesApiHelper.ReadJsonAsync(response);
        Assert.Equal(3, body.RootElement.GetProperty("assigned").GetInt32());
        Assert.Equal("Cuota mensual", body.RootElement.GetProperty("feeTypeName").GetString());
    }

    [Fact]
    public async Task Assign_NonMonthlyType_Returns400TypeNotMonthly()
    {
        using var fixture = new ApiFixture();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(
            fixture, name: "Cuota anual", period: FeePeriod.Annual);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            $"/api/v1/fee-types/{feeType.Id}/assign-to-active-members",
            body: null,
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("fees.type_not_monthly", problem.RootElement.GetProperty("code").GetString());
    }
}
