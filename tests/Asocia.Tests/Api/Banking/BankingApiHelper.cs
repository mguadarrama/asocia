using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api.Banking;

// Ayudas locales de los tests de la API de banco. Se piden el CSRF y el JSON
// con el cliente autenticado, no con el anónimo de ApiFixture: el token
// antiforgery va ligado a la identidad y con la cabecera X-Test-Member cambia
// en cada petición.
internal static class BankingApiHelper
{
    internal static async Task<string> GetCsrfAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/auth/csrf");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("token").GetString() ?? "";
    }

    internal static Task<HttpResponseMessage> GetAsync(HttpClient client, string url) =>
        SendAsync(client, HttpMethod.Get, url, body: null, csrf: null);

    internal static Task<HttpResponseMessage> PostAsync(
        HttpClient client, string url, object? body, string? csrf) =>
        SendAsync(client, HttpMethod.Post, url, body, csrf);

    internal static Task<HttpResponseMessage> PutAsync(
        HttpClient client, string url, object? body, string? csrf) =>
        SendAsync(client, HttpMethod.Put, url, body, csrf);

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

    internal static async Task<HttpResponseMessage> PostMultipartAsync(
        HttpClient client,
        string url,
        Stream file,
        string fileName,
        IEnumerable<KeyValuePair<string, string?>> fields,
        string? csrf)
    {
        using var form = new MultipartFormDataContent();
        var content = new StreamContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.ms-excel");
        form.Add(content, "file", fileName);
        foreach (var (name, value) in fields)
        {
            form.Add(new StringContent(value ?? ""), name);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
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

    internal static Task<Member> AddTreasurerAsync(SharedApiFixture fixture) =>
        fixture.AddMemberAsync(
            email: $"tesorera-{Guid.NewGuid():N}@example.org", role: AppRole.Treasurer);

    internal static async Task<BankAccount> SeedAccountAsync(
        ApiFixture fixture,
        string displayName = "Cuenta principal",
        string iban = "ES0000000000000000000000")
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = TestData.BankAccount(
            displayName: displayName, iban: iban, time: fixture.Time);
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();
        return account;
    }

    internal static async Task<BankStatementImport> SeedImportAsync(
        ApiFixture fixture,
        int accountId,
        int? importedByMemberId = null,
        string fileName = "moviments.xls")
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var import = new BankStatementImport
        {
            BankAccountId = accountId,
            OriginalFileName = fileName,
            FileSha256 = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            ImportedAtUtc = fixture.Time.GetUtcNow().UtcDateTime,
            ImportedByMemberId = importedByMemberId,
            TotalRows = 2,
            NewRows = 2,
        };
        db.BankStatementImports.Add(import);
        await db.SaveChangesAsync();
        return import;
    }

    internal static async Task<BankTransaction> SeedTransactionAsync(
        ApiFixture fixture,
        int accountId,
        decimal amount,
        BankTransactionStatus status = BankTransactionStatus.Unreviewed,
        string movement = "TRANSF AL SEU FAVOR",
        string details = "MARTA PUIG SOLER",
        DateOnly? bookingDate = null)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var importId = await db.BankStatementImports
            .Where(i => i.BankAccountId == accountId)
            .Select(i => i.Id)
            .FirstOrDefaultAsync();
        if (importId == 0)
        {
            var import = await SeedImportAsync(fixture, accountId);
            importId = import.Id;
        }

        var date = bookingDate ?? new DateOnly(2027, 3, 12);
        var transaction = new BankTransaction
        {
            BankAccountId = accountId,
            ImportId = importId,
            BookingDate = date,
            ValueDate = date,
            Movement = movement,
            Details = details,
            Amount = amount,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = status,
        };
        db.BankTransactions.Add(transaction);
        await db.SaveChangesAsync();
        return transaction;
    }

    // Socio con cuota mensual válida: es el caso de Revisar ingresos.
    internal static async Task<Member> SeedMonthlyMemberAsync(
        ApiFixture fixture,
        decimal amount = 150m,
        DateOnly? joinedOn = null,
        string firstName = "Marta",
        string lastName = "Puig Soler")
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var feeType = TestData.FeeType(
            name: $"Cuota mensual {Guid.NewGuid():N}",
            period: FeePeriod.Monthly,
            defaultAmount: amount);
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        var member = TestData.Member(
            firstName: firstName,
            lastName: lastName,
            email: $"mensual-{Guid.NewGuid():N}@example.org",
            joinedOn: joinedOn ?? new DateOnly(2026, 12, 1),
            time: fixture.Time);
        member.RecurringFeeTypeId = feeType.Id;
        db.Members.Add(member);
        await db.SaveChangesAsync();
        return member;
    }

    // Socio sin cuota mensual con las deudas indicadas, para probar el
    // reparto entre varias cuotas de una confirmación.
    internal static async Task<(Member Member, IReadOnlyList<FeeCharge> Charges)>
        SeedMemberWithChargesAsync(ApiFixture fixture, params decimal[] amounts)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var feeType = TestData.FeeType(
            name: $"Cuota puntual {Guid.NewGuid():N}",
            kind: FeeKind.Extraordinary,
            period: FeePeriod.None,
            defaultAmount: amounts.FirstOrDefault());
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        var member = TestData.Member(
            email: $"puntual-{Guid.NewGuid():N}@example.org", time: fixture.Time);
        db.Members.Add(member);
        await db.SaveChangesAsync();

        var charges = amounts
            .Select((amount, index) => new FeeCharge
            {
                MemberId = member.Id,
                FeeTypeId = feeType.Id,
                Concept = $"Deuda inventada {index + 1}",
                Amount = amount,
                DueDate = new DateOnly(2027, 3, 31),
                CreatedAtUtc = fixture.Time.GetUtcNow().UtcDateTime,
            })
            .ToList();
        db.FeeCharges.AddRange(charges);
        await db.SaveChangesAsync();
        return (member, charges);
    }

    internal static async Task<IReadOnlyList<FeePayment>> PaymentsOfTransactionAsync(
        ApiFixture fixture, int transactionId)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeePayments
            .Where(p => p.BankTransactionId == transactionId)
            .OrderBy(p => p.Id)
            .ToListAsync();
    }

    internal static async Task<BankTransaction?> FindTransactionAsync(
        ApiFixture fixture, int transactionId)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.BankTransactions.FindAsync(transactionId);
    }

    internal static async Task<BankAccount?> FindAccountAsync(
        ApiFixture fixture, int accountId)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.BankAccounts.FindAsync(accountId);
    }

    internal static string FixturePath(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
            && !File.Exists(Path.Combine(directory.FullName, "Asocia.slnx")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new InvalidOperationException("No se encuentra la raíz del repositorio.");
        }

        return Path.Combine(
            directory.FullName, "tests", "Asocia.Tests", "Fixtures", "Banking", name);
    }
}
