using System.Net;
using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Fees;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Auth;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Tarea 052: cuentas técnicas (admin que no es socio). Todo con datos
// inventados: ni números de socio ni emails reales.
public sealed class SystemAccountTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    [Fact]
    public async Task Bootstrap_CreatesSystemAccount_WithoutNumber_AndWithAdminRole()
    {
        using var fixture = new AuthFixture(
            AuthFixture.Settings(bootstrapAdmin: "admin.inicial@example.org"));

        var admin = await WaitForAdminAsync(fixture.Services);

        Assert.True(admin.IsSystemAccount);
        Assert.Null(admin.MemberNumber);
        Assert.Equal("admin.inicial@example.org", admin.Email);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.True(await db.MemberRoles.AnyAsync(
            r => r.MemberId == admin.Id && r.Role == AppRole.Admin));
        Assert.False(await db.FeeCharges.AnyAsync(c => c.MemberId == admin.Id));
    }

    [Fact]
    public async Task SystemAccount_SignsIn_WithMagicLink()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        await CreateSystemAccountAsync(fixture.Services, "tecnic@example.org");

        var raw = await RequestLinkAsync(fixture, "tecnic@example.org");
        var login = await ConsumeAsync(fixture, raw);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        var home = await fixture.Client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
        var html = WebUtility.HtmlDecode(await home.Content.ReadAsStringAsync());
        Assert.Contains("Tècnic Inventat", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NotInMemberListNorExport_NorCountedAsActive()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await SeedRealMemberAsync(factory.Services, "socia.real@example.org", AppRole.Admin);
        await CreateSystemAccountAsync(factory.Services, "tecnic@example.org");
        await SeedMonthlyFeeTypeAsync(factory.Services);

        var list = await MembersTestHelper.GetStringAsync(client, adminId, "/Members?Status=all");
        Assert.Contains("socia.real@example.org", list, StringComparison.Ordinal);
        Assert.DoesNotContain("tecnic@example.org", list, StringComparison.Ordinal);

        var export = await MembersTestHelper.GetStringAsync(client, adminId, "/Members?handler=Export&Status=all");
        Assert.Contains("socia.real@example.org", export, StringComparison.Ordinal);
        Assert.DoesNotContain("tecnic@example.org", export, StringComparison.Ordinal);

        // Solo el socio real cuenta como activo sin cuota (la cuenta
        // técnica no se cuenta ni se le asigna nada).
        var types = await MembersTestHelper.GetStringAsync(client, adminId, "/Fees/Types");
        Assert.Contains("a 1 socios activos", types, StringComparison.Ordinal);

        var assign = await MembersTestHelper.PostFormAsync(
            client, adminId, "/Fees/Types?handler=Assign", new Dictionary<string, string?>());
        Assert.Equal(HttpStatusCode.Redirect, assign.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = await db.Members.SingleAsync(m => m.IsSystemAccount);
        Assert.Null(account.RecurringFeeTypeId);
        Assert.False(await db.FeeCharges.AnyAsync(c => c.MemberId == account.Id));
    }

    [Fact]
    public async Task EnsureCharges_IgnoresSystemAccounts_AndMonthChargeThrows()
    {
        using var factory = CreateFactory();
        var feeTypeId = await SeedMonthlyFeeTypeAsync(factory.Services);
        var accountId = await CreateSystemAccountAsync(factory.Services, "tecnic@example.org");

        // Se fuerza la cuota mensual para comprobar que, aunque haya un dato
        // mal puesto, el servicio no genera meses para una cuenta técnica.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var account = (await db.Members.FindAsync(accountId))!;
            account.RecurringFeeTypeId = feeTypeId;
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var recurring = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            var created = await recurring.EnsureChargesAsync(new DateOnly(2027, 4, 1));
            Assert.Equal(0, created);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => recurring.EnsureMonthChargeAsync(accountId, new DateOnly(2027, 4, 1)));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.False(await db.FeeCharges.AnyAsync(c => c.MemberId == accountId));
        }
    }

    [Fact]
    public async Task MatcherAndOtherMemberSearch_IgnoreSystemAccounts_EvenIfTextMatches()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var treasurerId = await SeedRealMemberAsync(
            factory.Services, "tresorera@example.org", AppRole.Treasurer);
        var accountId = await CreateSystemAccountAsync(
            factory.Services, "tecnic@example.org", "Tecnica Administradora");

        int transactionId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var feeType = TestData.FeeType();
            db.FeeTypes.Add(feeType);
            await db.SaveChangesAsync();

            // Dato mal puesto a propósito: una cuota de la cuenta técnica.
            // El emparejador no debe proponerla aunque el texto coincida.
            db.FeeCharges.Add(TestData.FeeCharge(accountId, feeType.Id, amount: 30m));
            await db.SaveChangesAsync();

            var account = TestData.BankAccount();
            db.BankAccounts.Add(account);
            await db.SaveChangesAsync();
            var import = new BankStatementImport
            {
                BankAccountId = account.Id,
                OriginalFileName = "moviments.xls",
                FileSha256 = Guid.NewGuid().ToString("N"),
                ImportedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc),
            };
            db.BankStatementImports.Add(import);
            await db.SaveChangesAsync();
            var transaction = new BankTransaction
            {
                BankAccountId = account.Id,
                ImportId = import.Id,
                BookingDate = new DateOnly(2027, 3, 30),
                ValueDate = new DateOnly(2027, 3, 30),
                Movement = "TRANSFERÈNCIA",
                Details = "TECNICA ADMINISTRADORA",
                Amount = 30m,
                Balance = 1030m,
                Fingerprint = Guid.NewGuid().ToString("N"),
                Status = BankTransactionStatus.Unreviewed,
            };
            db.BankTransactions.Add(transaction);
            await db.SaveChangesAsync();
            transactionId = transaction.Id;
        }

        var page = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Banking/Reconcile");
        Assert.DoesNotContain("Tecnica Administradora", page, StringComparison.Ordinal);

        var search = await MembersTestHelper.GetStringAsync(
            client, treasurerId,
            $"/Banking/Reconcile?handler=SearchMembers&assign={transactionId}&q=tecnica");
        Assert.DoesNotContain("Tecnica Administradora", search, StringComparison.Ordinal);
        Assert.DoesNotContain("tecnic@example.org", search, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AssigningTreasurerRole_ToSystemAccount_ShowsError()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await SeedRealMemberAsync(factory.Services, "admin@example.org", AppRole.Admin);
        var accountId = await CreateSystemAccountAsync(factory.Services, "tecnic@example.org");

        var response = await MembersTestHelper.PostFormAsync(
            client, adminId, "/Settings/Roles",
            new Dictionary<string, string?>
            {
                ["MemberId"] = accountId.ToString(),
                ["SelectedRoles"] = "Treasurer",
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("Una cuenta técnica solo puede tener el rol Admin.", html, StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.True(await db.MemberRoles.AnyAsync(
            r => r.MemberId == accountId && r.Role == AppRole.Admin));
        Assert.False(await db.MemberRoles.AnyAsync(
            r => r.MemberId == accountId && r.Role == AppRole.Treasurer));
    }

    [Fact]
    public async Task LastAdminSystemAccount_CannotBeDeleted()
    {
        using var factory = CreateFactory();
        var accountId = await CreateSystemAccountAsync(factory.Services, "tecnic@example.org");

        // La cuenta es la única Admin activa: el servicio no la deja borrar
        // aunque quien lo pida sea otra cuenta (por ejemplo, un script).
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var error = await SystemAccountService.DeleteAsync(
                db, accountId, currentMemberId: int.MaxValue);
            Assert.Equal(SystemAccountError.LastAdmin, error);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.True(await db.Members.AnyAsync(m => m.Id == accountId));
        }

        // Con otro administrador activo sí se puede borrar: no deja la
        // aplicación sin gobierno.
        _ = await SeedRealMemberAsync(factory.Services, "admin@example.org", AppRole.Admin);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var admin = await db.Members.SingleAsync(m => m.Email == "admin@example.org");
            var error = await SystemAccountService.DeleteAsync(db, accountId, admin.Id);
            Assert.Equal(SystemAccountError.None, error);
            Assert.False(await db.Members.AnyAsync(m => m.Id == accountId));
        }
    }

    [Fact]
    public async Task OwnSystemAccount_CannotBeDeletedFromRolesPage()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var accountId = await CreateSystemAccountAsync(factory.Services, "tecnic@example.org");

        var response = await MembersTestHelper.PostFormAsync(
            client, accountId, "/Settings/Roles?handler=DeleteSystemAccount",
            new Dictionary<string, string?> { ["id"] = accountId.ToString() });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("tu propia cuenta", html, StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.True(await db.Members.AnyAsync(m => m.Id == accountId));
    }

    [Fact]
    public async Task Convert_AdminMemberWithoutData_BecomesSystemAccount()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await SeedRealMemberAsync(factory.Services, "admin@example.org", AppRole.Admin);
        var memberId = await SeedRealMemberAsync(factory.Services, "voluntari@example.org", AppRole.Admin);

        var response = await MembersTestHelper.PostFormAsync(
            client, adminId, $"/Members/Details/{memberId}?handler=ConvertToSystemAccount",
            new Dictionary<string, string?>());

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var converted = (await db.Members.FindAsync(memberId))!;
        Assert.True(converted.IsSystemAccount);
        Assert.Null(converted.MemberNumber);
        Assert.Null(converted.RecurringFeeTypeId);
        Assert.Null(converted.RecurringFeeAmount);
        var roles = await db.MemberRoles
            .Where(r => r.MemberId == memberId)
            .Select(r => r.Role)
            .ToListAsync();
        Assert.Equal([AppRole.Admin], roles);
    }

    [Fact]
    public async Task Convert_MemberWithCharges_IsRejected()
    {
        using var factory = CreateFactory();
        var memberId = await SeedRealMemberAsync(factory.Services, "socia@example.org", AppRole.Admin);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var feeType = TestData.FeeType();
            db.FeeTypes.Add(feeType);
            await db.SaveChangesAsync();
            db.FeeCharges.Add(TestData.FeeCharge(memberId, feeType.Id));
            await db.SaveChangesAsync();
        }

        SystemAccountError error;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            error = await SystemAccountService.ConvertAsync(
                db, scope.ServiceProvider.GetRequiredService<TimeProvider>(), memberId);
        }

        Assert.Equal(SystemAccountError.MemberHasData, error);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = (await db.Members.FindAsync(memberId))!;
            Assert.False(member.IsSystemAccount);
            Assert.NotNull(member.MemberNumber);
        }

        // La página tampoco enseña el botón cuando hay cuotas.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.False(await SystemAccountService.CanConvertAsync(db, memberId));
        }

    }

    [Fact]
    public async Task Import_RejectsEmailOfSystemAccount_WithTranslatedError()
    {
        using var factory = CreateFactory();
        await CreateSystemAccountAsync(factory.Services, "tecnic@example.org");

        var csv = "MemberNumber;FirstName;LastName;Email;Phone;NationalId;BirthDate;Address;JoinedOn\n"
            + "9001;Tecnica;Inventada;tecnic@example.org;;;;;";
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
        var preview = await registry.PreviewImportAsync(csv);

        Assert.Empty(preview.ValidRows);
        var row = Assert.Single(preview.ErrorRows);
        Assert.Contains(
            row.Violations,
            v => v.Code == MemberRuleCode.EmailBelongsToSystemAccount);
    }

    private static async Task<int> SeedRealMemberAsync(
        IServiceProvider services, string email, params AppRole[] roles)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(email: email);
        db.Members.Add(member);
        await db.SaveChangesAsync();
        foreach (var role in roles)
        {
            db.MemberRoles.Add(TestData.Role(member.Id, role));
        }

        await db.SaveChangesAsync();
        return member.Id;
    }

    private static async Task<int> CreateSystemAccountAsync(
        IServiceProvider services, string email, string firstName = "Tècnic Inventat")
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var time = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var (account, error) = await SystemAccountService.CreateAsync(db, time, firstName, email);
        Assert.Equal(SystemAccountError.None, error);
        return account!.Id;
    }

    private static async Task<int> SeedMonthlyFeeTypeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var feeType = TestData.FeeType(
            name: "Cuota mensual", kind: FeeKind.Periodic, period: FeePeriod.Monthly);
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();
        return feeType.Id;
    }

    private static async Task<Member> WaitForAdminAsync(IServiceProvider services)
    {
        for (var i = 0; i < 50; i++)
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var adminId = await db.MemberRoles
                .Where(r => r.Role == AppRole.Admin)
                .Select(r => r.MemberId)
                .FirstOrDefaultAsync();
            if (adminId != 0)
            {
                return (await db.Members.FindAsync(adminId))!;
            }

            await Task.Delay(200);
        }

        throw new Xunit.Sdk.XunitException("El administrador inicial no se ha creado.");
    }

    private static async Task<string> RequestLinkAsync(AuthFixture fixture, string email)
    {
        var token = await AuthFixture.AntiforgeryTokenAsync(fixture.Client, "/Auth/Login");
        var post = await AuthFixture.PostFormAsync(
            fixture.Client, "/Auth/Login",
            new Dictionary<string, string> { ["Email"] = email }, token);
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);

        await AuthFixture.WaitForOutboxAsync(fixture.Services, email, 1);
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var row = await db.OutboxMessages
            .Where(m => m.ToAddress == email)
            .OrderByDescending(m => m.Id)
            .FirstAsync();
        return AuthFixture.ExtractTokenFromOutbox(
            AuthFixture.DecryptBody(fixture.Services, row.HtmlBody));
    }

    private static async Task<HttpResponseMessage> ConsumeAsync(AuthFixture fixture, string raw)
    {
        var get = await fixture.Client.GetAsync(
            "/Auth/Verify?token=" + Uri.EscapeDataString(raw));
        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);
        var location = get.Headers.Location?.ToString() ?? "";
        var token = await AuthFixture.AntiforgeryTokenAsync(fixture.Client, location);
        return await AuthFixture.PostFormAsync(
            fixture.Client, location, new Dictionary<string, string>(), token);
    }
}
