using System.Net;
using System.Text;
using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api.Ledger;

// /api/v1/ledger/export y /summary: los dos CSV para la gestoria. Se comprueba
// el formato del fichero, el idioma de las cabeceras, el socio y su NIF, lo
// que falta por clasificar y los rangos que no valen.
public sealed class LedgerExportApiTests
{
    [Fact]
    public async Task GetExport_ReturnsBomCsvWithSpanishHeaders()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var insurance = await LedgerApiHelper.SeedCategoryAsync(
            fixture, name: "Seguros", kind: LedgerCategoryKind.Expense);
        await LedgerApiHelper.SeedTransactionAsync(
            fixture,
            amount: -50m,
            status: BankTransactionStatus.Categorized,
            movement: "REBUT",
            details: "ASSEGURANCA LOCAL",
            categoryId: insurance.Id,
            bookingDate: new DateOnly(2027, 2, 10));
        var cash = await LedgerApiHelper.SeedCashAccountAsync(fixture, openingBalance: 0);
        await LedgerApiHelper.SeedCashEntryAsync(
            fixture, cash.Id, amount: 20m, date: new DateOnly(2027, 2, 15),
            description: "Venta de camisetas");
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/ledger/export?from=2027-02-01&to=2027-02-28");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(
            "contabilidad-2027-02-01-2027-02-28.csv",
            response.Content.Headers.ContentDisposition?.FileNameStar
                ?? response.Content.Headers.ContentDisposition?.FileName
                ?? "");

        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var lines = Lines(bytes);

        Assert.Equal(
            "Fecha;Tipo de cuenta;Cuenta;Concepto;Importe;Tipo;Categoría;Nº de socio;Socio;NIF;Estado;Referencia del cobro;Justificante",
            lines[0]);
        Assert.Contains(
            "10/02/2027;Banco;Cuenta principal;REBUT - ASSEGURANCA LOCAL;-50,00;Gasto;Seguros;;;;Clasificado;;No",
            lines);
        Assert.Contains(
            "15/02/2027;Caja;Caja;Venta de camisetas;20,00;Ingreso;;;;;Sin clasificar;;No",
            string.Join('\n', lines));
    }

    [Fact]
    public async Task GetExport_InCatalan_TranslatesHeadersAndValues()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var cash = await LedgerApiHelper.SeedCashAccountAsync(fixture, openingBalance: 0);
        await LedgerApiHelper.SeedCashEntryAsync(fixture, cash.Id, amount: 20m);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/ledger/export?from=2027-02-01&to=2027-02-28&culture=ca");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var lines = Lines(await response.Content.ReadAsByteArrayAsync());
        Assert.StartsWith("Data;Tipus de compte;Compte;Concepte;Import;", lines[0]);
        Assert.Contains(";Caixa;", lines[1]);
        Assert.Contains(";Ingrés;", lines[1]);
    }

    [Fact]
    public async Task GetExport_FeeMovementCarriesMemberNumberNameAndNif()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var member = await SeedMemberWithNifAsync(fixture, number: 42, nationalId: "00000000T");
        var transaction = await LedgerApiHelper.SeedTransactionAsync(
            fixture,
            amount: 30m,
            status: BankTransactionStatus.Matched,
            movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER",
            bookingDate: new DateOnly(2027, 2, 20));
        var paymentId = await SeedFeePaymentAsync(
            fixture, member.Id, amount: 30m, new DateOnly(2027, 2, 20), transaction.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/ledger/export?from=2027-02-01&to=2027-02-28");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = string.Join('\n', Lines(await response.Content.ReadAsByteArrayAsync()));
        Assert.Contains(";42;Marta Puig Soler;00000000T;Clasificado;#", body);
        Assert.Contains($"#{paymentId} 2027-02", body);
    }

    [Fact]
    public async Task GetSummary_GroupsTotalsByCategory()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var grant = await LedgerApiHelper.SeedCategoryAsync(
            fixture, name: "Subvención", kind: LedgerCategoryKind.Income);
        var electricity = await LedgerApiHelper.SeedCategoryAsync(
            fixture, name: "Luz", kind: LedgerCategoryKind.Expense, sortOrder: 20);
        await LedgerApiHelper.SeedTransactionAsync(
            fixture, amount: 100m, status: BankTransactionStatus.Categorized,
            categoryId: grant.Id, bookingDate: new DateOnly(2027, 2, 5));
        await LedgerApiHelper.SeedTransactionAsync(
            fixture, amount: -20m, status: BankTransactionStatus.Categorized,
            categoryId: electricity.Id, bookingDate: new DateOnly(2027, 2, 8));
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/ledger/export/summary?from=2027-02-01&to=2027-02-28");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(
            "contabilidad-resumen-2027-02-01-2027-02-28.csv",
            response.Content.Headers.ContentDisposition?.FileNameStar
                ?? response.Content.Headers.ContentDisposition?.FileName
                ?? "");
        var lines = Lines(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("Categoría;Tipo;Importe", lines[0]);
        Assert.Contains("Subvención;Ingreso;100,00", lines);
        Assert.Contains("Luz;Gasto;20,00", lines);
    }

    [Fact]
    public async Task GetExport_EndBeforeStart_ReturnsCodedValidationError()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/ledger/export?from=2027-03-01&to=2027-02-01");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.export_range_invalid", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task GetExport_RangeLongerThanTwoYears_ReturnsCodedValidationError()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/ledger/export?from=2025-01-01&to=2027-01-02");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.export_range_too_long", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task GetExport_MissingOrInvalidDates_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var missing = await LedgerApiHelper.GetAsync(client, "/api/v1/ledger/export");
        var invalid = await LedgerApiHelper.GetAsync(
            client, "/api/v1/ledger/export?from=01/02/2027&to=2027-02-28");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        using var missingProblem = await ApiFixture.ReadProblemAsync(missing);
        Assert.Equal("validation.failed", LedgerApiHelper.Code(missingProblem));
        Assert.True(
            missingProblem.RootElement.GetProperty("errors").TryGetProperty("from", out _));

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var invalidProblem = await ApiFixture.ReadProblemAsync(invalid);
        Assert.Equal("validation.failed", LedgerApiHelper.Code(invalidProblem));
        Assert.True(
            invalidProblem.RootElement.GetProperty("errors").TryGetProperty("from", out _));
    }

    private static async Task<Member> SeedMemberWithNifAsync(
        ApiFixture fixture, int number, string nationalId)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(
            email: $"socia.cuota.{Guid.NewGuid():N}@example.org", time: fixture.Time);
        member.MemberNumber = number;
        member.NationalId = nationalId;
        db.Members.Add(member);
        await db.SaveChangesAsync();
        return member;
    }

    private static async Task<int> SeedFeePaymentAsync(
        ApiFixture fixture,
        int memberId,
        decimal amount,
        DateOnly paidOn,
        int bankTransactionId)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var feeType = TestData.FeeType(
            name: $"Cuota mensual {Guid.NewGuid():N}",
            kind: FeeKind.Periodic,
            period: FeePeriod.Monthly,
            defaultAmount: amount);
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        var month = new DateOnly(paidOn.Year, paidOn.Month, 1);
        var charge = TestData.FeeCharge(
            memberId, feeType.Id, amount, periodStart: month, dueDate: month.AddDays(9));
        charge.PeriodEnd = month.AddMonths(1).AddDays(-1);
        charge.Concept = month.ToString("yyyy-MM");
        db.FeeCharges.Add(charge);
        await db.SaveChangesAsync();

        var payment = new FeePayment
        {
            FeeChargeId = charge.Id,
            Amount = amount,
            PaidOn = paidOn,
            Method = PaymentMethod.BankTransfer,
            BankTransactionId = bankTransactionId,
            RecordedAtUtc = fixture.Time.GetUtcNow().UtcDateTime,
        };
        db.FeePayments.Add(payment);
        await db.SaveChangesAsync();
        return payment.Id;
    }

    private static string[] Lines(byte[] bytes) =>
        Encoding.UTF8.GetString(bytes[3..])
            .ReplaceLineEndings("\n")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);
}
