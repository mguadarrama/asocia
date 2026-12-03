using System.Net.Http.Json;
using System.Text.Json;
using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api.Fees;

// Ayudas locales de los tests de la API de cuotas. Se piden el CSRF y el
// JSON con el cliente autenticado, no con el anonimo de ApiFixture: el token
// antiforgery va ligado a la identidad y con la cabecera X-Test-Member cambia
// en cada peticion.
internal static class FeesApiHelper
{
    internal static async Task<string> GetCsrfAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/auth/csrf");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("token").GetString() ?? "";
    }

    internal static Task<HttpResponseMessage> PostAsync(
        HttpClient client, string url, object? body, string? csrf) =>
        SendAsync(client, HttpMethod.Post, url, body, csrf);

    internal static Task<HttpResponseMessage> PutAsync(
        HttpClient client, string url, object? body, string? csrf) =>
        SendAsync(client, HttpMethod.Put, url, body, csrf);

    internal static Task<HttpResponseMessage> DeleteAsync(
        HttpClient client, string url, string? csrf) =>
        SendAsync(client, HttpMethod.Delete, url, null, csrf);

    internal static Task<HttpResponseMessage> GetAsync(HttpClient client, string url) =>
        SendAsync(client, HttpMethod.Get, url, null, null);

    internal static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        object? body,
        string? csrf)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (csrf is not null)
        {
            request.Headers.Add("X-XSRF-TOKEN", csrf);
        }

        return await client.SendAsync(request);
    }

    internal static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    // --- Datos inventados -------------------------------------------------

    internal static Task<Member> AddTreasurerAsync(ApiFixture fixture) =>
        fixture.AddMemberAsync(
            email: $"tesorera-{Guid.NewGuid():N}@example.org", role: AppRole.Treasurer);

    internal static async Task<FeeType> SeedFeeTypeAsync(
        ApiFixture fixture,
        string name = "Cuota mensual",
        FeeKind kind = FeeKind.Periodic,
        FeePeriod period = FeePeriod.Monthly,
        decimal defaultAmount = 60,
        bool isActive = true)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var feeType = TestData.FeeType(
            name: name,
            kind: kind,
            period: period,
            defaultAmount: defaultAmount,
            isActive: isActive);
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();
        return feeType;
    }

    internal static async Task<FeeCharge> SeedChargeAsync(
        ApiFixture fixture,
        int memberId,
        int feeTypeId,
        decimal amount = 60,
        DateOnly? periodStart = null,
        DateOnly? dueDate = null,
        string concept = "Cuota anual 2027")
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var charge = TestData.FeeCharge(
            memberId,
            feeTypeId,
            amount: amount,
            periodStart: periodStart,
            dueDate: dueDate,
            time: fixture.Time);
        charge.Concept = concept;
        db.FeeCharges.Add(charge);
        await db.SaveChangesAsync();
        return charge;
    }

    internal static async Task<FeePayment> SeedPaymentAsync(
        ApiFixture fixture,
        int chargeId,
        decimal amount = 60,
        PaymentMethod method = PaymentMethod.Cash,
        int? bankTransactionId = null,
        string? notes = null)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var payment = TestData.FeePayment(chargeId, amount, time: fixture.Time);
        payment.Method = method;
        payment.BankTransactionId = bankTransactionId;
        payment.Notes = notes;
        db.FeePayments.Add(payment);
        await db.SaveChangesAsync();
        return payment;
    }

    // Pago de un movimiento del banco: hace falta la cuenta y la importacion
    // por las claves foraneas. Asi se prueba el 409 de un pago bancario y el
    // deshacer la conciliacion de verdad.
    internal static async Task<FeePayment> SeedBankPaymentAsync(
        ApiFixture fixture,
        int chargeId,
        decimal amount = 60)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var account = TestData.BankAccount(time: fixture.Time);
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();

        var import = new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = "extracto-inventado.xls",
            FileSha256 = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            ImportedAtUtc = fixture.Time.GetUtcNow().UtcDateTime,
            TotalRows = 1,
            NewRows = 1,
        };
        db.BankStatementImports.Add(import);
        await db.SaveChangesAsync();

        var transaction = new BankTransaction
        {
            BankAccountId = account.Id,
            ImportId = import.Id,
            BookingDate = new DateOnly(2027, 3, 20),
            ValueDate = new DateOnly(2027, 3, 20),
            Movement = "TRANSF AL SEU FAVOR",
            Details = "Cuota de socia inventada",
            Amount = amount,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = BankTransactionStatus.Matched,
        };
        db.BankTransactions.Add(transaction);
        await db.SaveChangesAsync();

        var payment = TestData.FeePayment(chargeId, amount, time: fixture.Time);
        payment.Method = PaymentMethod.BankTransfer;
        payment.BankTransactionId = transaction.Id;
        db.FeePayments.Add(payment);
        await db.SaveChangesAsync();
        return payment;
    }

    internal static async Task<FeeCharge?> FindChargeAsync(ApiFixture fixture, int chargeId)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeeCharges.FindAsync(chargeId);
    }

    internal static async Task<FeePayment?> FindPaymentAsync(ApiFixture fixture, int paymentId)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeePayments.FindAsync(paymentId);
    }

    internal static async Task<FeeType?> FindFeeTypeAsync(ApiFixture fixture, int feeTypeId)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeeTypes.FindAsync(feeTypeId);
    }
}
