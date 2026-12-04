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

        var csv = "MemberNumber;FirstName;LastName;Email;Phone;NationalId;JoinedOn\n"
            + "9001;Tecnica;Inventada;tecnic@example.org;;;";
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
}
