using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Lecturas de las páginas de socios (tarea 210): filtros, orden natural,
// paginación, ficha completa y datos de los formularios. SQLite real y datos
// inventados.
public sealed class MemberDirectoryServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory()
    {
        var factory = new AsociaWebFactory(_data.Path);
        _ = factory.CreateClient();
        return factory;
    }

    private static async Task SetAliasAsync(
        IServiceProvider services, int memberId, string? alias)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        (await db.Members.FindAsync(memberId))!.Alias = alias;
        await db.SaveChangesAsync();
    }

    private static async Task SetLastLoginAsync(
        IServiceProvider services, int memberId, DateTime? atUtc)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        (await db.Members.FindAsync(memberId))!.LastLoginAtUtc = atUtc;
        await db.SaveChangesAsync();
    }

    private static async Task<int> SeedMonthlyFeeTypeAsync(
        IServiceProvider services, string name = "Cuota mensual")
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var type = TestData.FeeType(
            name: name, kind: FeeKind.Periodic, period: FeePeriod.Monthly);
        db.FeeTypes.Add(type);
        await db.SaveChangesAsync();
        return type.Id;
    }

    private static async Task SetRetentionYearsAsync(
        IServiceProvider services, int? years)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var settings = await db.AssociationSettings.FindAsync(1);
        if (settings is null)
        {
            settings = new AssociationSettings { Id = 1, Name = "Asocia" };
            db.AssociationSettings.Add(settings);
        }

        settings.AnonymizeAfterYears = years;
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<IAssociationSettingsProvider>().Invalidate();
    }

    [Fact]
    public async Task ListAsync_DefaultActive_FiltersAndOrdersNaturally_AndExcludesSystemAccounts()
    {
        using var factory = CreateFactory();
        var anna = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "anna@example.org", firstName: "Anna",
            lastName: "Roca Puig", number: 41);
        var marta = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "marta@example.org", firstName: "Marta",
            lastName: "Roca Puig", number: 42);
        var quim = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "quim@example.org", firstName: "Quim",
            lastName: "Sol Vidal", number: 43);
        var left = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "baixa@example.org", firstName: "Baixa",
            lastName: "Cas", number: 44, leftOn: new DateOnly(2027, 2, 10));
        await SetAliasAsync(factory.Services, anna, "Parella");
        await SetAliasAsync(factory.Services, marta, "Parella");
        await SetAliasAsync(factory.Services, left, "Tieta");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var (account, error) = await SystemAccountService.CreateAsync(
                db, factory.Time, "Tècnica Prova", "tecnic@example.org");
            Assert.Equal(SystemAccountError.None, error);
            Assert.NotNull(account);
        }

        using var directoryScope = factory.Services.CreateScope();
        var directory = directoryScope.ServiceProvider.GetRequiredService<IMemberDirectoryService>();

        var page = await directory.ListAsync(new MemberListQuery(null, null));

        Assert.Equal(3, page.TotalCount);
        Assert.Equal(MemberListStatus.Active, page.Status);
        Assert.Equal([anna, marta, quim], page.Items.Select(m => m.Id));
        Assert.DoesNotContain(page.Items, m => m.Id == left);
        Assert.DoesNotContain(page.Items, m => m.IsSystemAccount);
        Assert.Equal("Anna Roca Puig", page.Items[0].FullName);
    }

    [Fact]
    public async Task ListAsync_LeftFilter_OrdersByLeaveDate_MostRecentFirst()
    {
        using var factory = CreateFactory();
        var older = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "antiga@example.org", firstName: "Antiga",
            number: 51, leftOn: new DateOnly(2026, 1, 10));
        var newer = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "recent@example.org", firstName: "Recent",
            number: 52, leftOn: new DateOnly(2026, 6, 20));

        using var scope = factory.Services.CreateScope();
        var directory = scope.ServiceProvider.GetRequiredService<IMemberDirectoryService>();

        var page = await directory.ListAsync(new MemberListQuery(null, "left"));

        Assert.Equal(MemberListStatus.Left, page.Status);
        Assert.Equal([newer, older], page.Items.Select(m => m.Id));
    }

    [Fact]
    public async Task ListAsync_Search_FindsByNameNumberEmailAndCoHolder()
    {
        using var factory = CreateFactory();
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "maria.roig@example.org", firstName: "Maria",
            lastName: "Roig Serra", number: 221);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            (await db.Members.FindAsync(memberId))!.CoHolderName = "Pep Vidal";
            await db.SaveChangesAsync();
        }

        using var directoryScope = factory.Services.CreateScope();
        var directory = directoryScope.ServiceProvider.GetRequiredService<IMemberDirectoryService>();

        foreach (var term in new[] { "221", "Roig", "maria.roig", "Pep Vidal" })
        {
            var page = await directory.ListAsync(new MemberListQuery(term, null));
            Assert.Contains(page.Items, m => m.Id == memberId);
        }

        var missing = await directory.ListAsync(new MemberListQuery("Inexistent", null));
        Assert.Empty(missing.Items);
    }

    [Fact]
    public async Task ListAsync_NeverAndNoEmail_OnlyCountActiveMembers()
    {
        using var factory = CreateFactory();
        var never = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "mai@example.org", firstName: "Mai",
            lastName: "Entrat", number: 61);
        var logged = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "dins@example.org", firstName: "Dins",
            lastName: "Entrat", number: 62);
        var noEmail = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "temporal@example.org", number: 63);
        var leftNoEmail = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "temporal2@example.org", number: 64,
            leftOn: new DateOnly(2026, 1, 1));
        using (var updateScope = factory.Services.CreateScope())
        {
            var db = updateScope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            (await db.Members.FindAsync(noEmail))!.Email = null;
            (await db.Members.FindAsync(leftNoEmail))!.Email = null;
            await db.SaveChangesAsync();
        }

        await SetLastLoginAsync(
            factory.Services, logged, new DateTime(2027, 1, 1, 9, 0, 0, DateTimeKind.Utc));

        using var scope = factory.Services.CreateScope();
        var directory = scope.ServiceProvider.GetRequiredService<IMemberDirectoryService>();

        var neverPage = await directory.ListAsync(new MemberListQuery(null, "never"));
        Assert.Contains(neverPage.Items, m => m.Id == never);
        Assert.Contains(neverPage.Items, m => m.Id == noEmail);
        Assert.DoesNotContain(neverPage.Items, m => m.Id == logged);
        Assert.DoesNotContain(neverPage.Items, m => m.Id == leftNoEmail);

        var noEmailPage = await directory.ListAsync(new MemberListQuery(null, "noemail"));
        Assert.Contains(noEmailPage.Items, m => m.Id == noEmail);
        Assert.DoesNotContain(noEmailPage.Items, m => m.Id == leftNoEmail);
        Assert.DoesNotContain(noEmailPage.Items, m => m.Id == never);
    }

    [Fact]
    public async Task ListAsync_Paginates_AfterNaturalOrder()
    {
        using var factory = CreateFactory();
        var two = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "dos@example.org", firstName: "Dos", number: 71);
        var ten = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "deu@example.org", firstName: "Deu", number: 72);
        var three = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tres@example.org", firstName: "Tres", number: 73);
        await SetAliasAsync(factory.Services, two, "2/1");
        await SetAliasAsync(factory.Services, ten, "10/1");
        await SetAliasAsync(factory.Services, three, "3/1");

        using var scope = factory.Services.CreateScope();
        var directory = scope.ServiceProvider.GetRequiredService<IMemberDirectoryService>();

        var first = await directory.ListAsync(new MemberListQuery(null, null, 1, 2));
        Assert.Equal(3, first.TotalCount);
        Assert.Equal(2, first.TotalPages);
        Assert.Equal([two, three], first.Items.Select(m => m.Id));

        var second = await directory.ListAsync(new MemberListQuery(null, null, 2, 2));
        Assert.Equal([ten], second.Items.Select(m => m.Id));

        var beyond = await directory.ListAsync(new MemberListQuery(null, null, 99, 2));
        Assert.Equal(2, beyond.PageNumber);
    }

    [Fact]
    public async Task ExportAsync_ReturnsFilteredRows_OrderedByNumber()
    {
        using var factory = CreateFactory();
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "dotze@example.org", firstName: "Dotze",
            lastName: "Exemple", number: 12);
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tres@example.org", firstName: "Tres",
            lastName: "Exemple", number: 3);
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "baixa@example.org", firstName: "Baixa",
            number: 1, leftOn: new DateOnly(2026, 1, 1));

        using var scope = factory.Services.CreateScope();
        var directory = scope.ServiceProvider.GetRequiredService<IMemberDirectoryService>();

        var rows = await directory.ExportAsync(new MemberListQuery(null, null));

        Assert.Equal([3, 12], rows.Select(r => r.MemberNumber));
        Assert.Equal("Tres", rows[0].FirstName);
        Assert.Equal("tres@example.org", rows[0].Email);
        Assert.DoesNotContain(rows, r => r.MemberNumber == 1);
    }

    [Fact]
    public async Task GetDetailsAsync_ReturnsHistoryActorNamesPendingChargesAndRetention()
    {
        using var factory = CreateFactory();
        await SetRetentionYearsAsync(factory.Services, 5);
        var actor = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "actor@example.org", firstName: "Ada",
            lastName: "Ministra", number: 700);
        var member = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "baixa@example.org", firstName: "Jordi",
            lastName: "Vila Roca", number: 701,
            leftOn: DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime).AddDays(-10));
        var feeTypeId = await SeedMonthlyFeeTypeAsync(factory.Services);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            db.MemberHistoryEntries.Add(new MemberHistoryEntry
            {
                MemberId = member,
                OccurredAtUtc = factory.Time.GetUtcNow().UtcDateTime,
                Kind = MemberHistoryKind.DataChanged,
                ByMemberId = actor,
                Details = "FirstName",
            });
            db.FeeCharges.Add(TestData.FeeCharge(member, feeTypeId, amount: 20));
            await db.SaveChangesAsync();
        }

        using var detailsScope = factory.Services.CreateScope();
        var directory = detailsScope.ServiceProvider.GetRequiredService<IMemberDirectoryService>();

        var details = await directory.GetDetailsAsync(member);

        Assert.NotNull(details);
        Assert.Equal("Jordi", details.Member.FirstName);
        Assert.False(details.Member.IsActive);
        Assert.False(details.RetentionElapsed);
        Assert.True(details.HasPendingCharges);
        Assert.False(details.CanConvertToSystemAccount);
        Assert.Contains(details.History, h => h.Kind == MemberHistoryKind.DataChanged);
        Assert.Equal("Ada Ministra", details.HistoryActorNames[actor]);
    }

    [Fact]
    public async Task GetDetailsAsync_RetentionElapsed_AndCanConvertToSystemAccount()
    {
        using var factory = CreateFactory();
        await SetRetentionYearsAsync(factory.Services, 1);
        var admin = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "admin@example.org", firstName: "Ada",
            lastName: "Ministra", number: 710, roles: AppRole.Admin);
        var old = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "antic@example.org", firstName: "Jordi",
            lastName: "Vila Roca", number: 711,
            leftOn: DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime).AddYears(-2));

        using var scope = factory.Services.CreateScope();
        var directory = scope.ServiceProvider.GetRequiredService<IMemberDirectoryService>();

        var oldDetails = await directory.GetDetailsAsync(old);
        Assert.True(oldDetails!.RetentionElapsed);

        var adminDetails = await directory.GetDetailsAsync(admin);
        Assert.True(adminDetails!.CanConvertToSystemAccount);

        var nonAdmin = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", firstName: "Soci",
            number: 712);
        var nonAdminDetails = await directory.GetDetailsAsync(nonAdmin);
        Assert.False(nonAdminDetails!.CanConvertToSystemAccount);
    }

    [Fact]
    public async Task GetDetailsAsync_SystemAccountOrMissing_ReturnsNull()
    {
        using var factory = CreateFactory();
        int accountId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var (account, _) = await SystemAccountService.CreateAsync(
                db, factory.Time, "Tècnica Prova", "tecnic@example.org");
            accountId = account!.Id;
        }

        using var detailsScope = factory.Services.CreateScope();
        var directory = detailsScope.ServiceProvider.GetRequiredService<IMemberDirectoryService>();

        Assert.Null(await directory.GetDetailsAsync(accountId));
        Assert.Null(await directory.GetDetailsAsync(999_999));
    }

    [Fact]
    public async Task GetCreateFormAsync_ReturnsNextNumberAndOnlyActiveMonthlyTypes()
    {
        using var factory = CreateFactory();
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 10);
        var monthly = await SeedMonthlyFeeTypeAsync(factory.Services, "Mensual activa");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            db.FeeTypes.Add(TestData.FeeType(
                name: "Mensual inactiva", kind: FeeKind.Periodic,
                period: FeePeriod.Monthly, isActive: false));
            db.FeeTypes.Add(TestData.FeeType(
                name: "Anual activa", kind: FeeKind.Periodic,
                period: FeePeriod.Annual, isActive: true));
            db.FeeTypes.Add(TestData.FeeType(
                name: "Extraordinaria", kind: FeeKind.Extraordinary,
                period: FeePeriod.None, isActive: true));
            await db.SaveChangesAsync();
        }

        using var formScope = factory.Services.CreateScope();
        var directory = formScope.ServiceProvider.GetRequiredService<IMemberDirectoryService>();

        var form = await directory.GetCreateFormAsync();

        Assert.Equal(11, form.NextMemberNumber);
        Assert.Equal(form.Today, DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime));
        Assert.Equal([monthly], form.MonthlyFeeTypes.Select(t => t.Id));
        Assert.Equal("Mensual activa", form.MonthlyFeeTypes[0].Name);
    }

    [Fact]
    public async Task GetEditFormAsync_CanEditEmail_DependsOnActorAndRoles()
    {
        using var factory = CreateFactory();
        var roleHolder = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", firstName: "Tresorera",
            number: 81, roles: AppRole.Treasurer);
        var plain = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", firstName: "Socia", number: 82);

        using var scope = factory.Services.CreateScope();
        var directory = scope.ServiceProvider.GetRequiredService<IMemberDirectoryService>();

        var asSecretary = await directory.GetEditFormAsync(roleHolder, actorIsAdmin: false);
        Assert.NotNull(asSecretary);
        Assert.False(asSecretary.CanEditEmail);
        Assert.Equal("Tresorera", asSecretary.Member.FirstName);

        var asAdmin = await directory.GetEditFormAsync(roleHolder, actorIsAdmin: true);
        Assert.True(asAdmin!.CanEditEmail);

        var plainAsSecretary = await directory.GetEditFormAsync(plain, actorIsAdmin: false);
        Assert.True(plainAsSecretary!.CanEditEmail);
    }

    [Fact]
    public async Task GetLeaveFormAsync_CountsOnlyUnpaidRecurringChargesAfterLeaveMonth()
    {
        using var factory = CreateFactory();
        var member = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "baixa@example.org", number: 91);
        var feeTypeId = await SeedMonthlyFeeTypeAsync(factory.Services);
        var leaveOn = new DateOnly(2027, 5, 10);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var unpaid = TestData.FeeCharge(
                member, feeTypeId, periodStart: new DateOnly(2027, 6, 1));
            unpaid.IsRecurring = true;
            var paid = TestData.FeeCharge(
                member, feeTypeId, periodStart: new DateOnly(2027, 7, 1));
            paid.IsRecurring = true;
            paid.Payments.Add(TestData.FeePayment(0, 60));
            var before = TestData.FeeCharge(
                member, feeTypeId, periodStart: new DateOnly(2027, 4, 1));
            before.IsRecurring = true;
            var manual = TestData.FeeCharge(
                member, feeTypeId, periodStart: new DateOnly(2027, 8, 1));
            manual.IsRecurring = false;
            db.FeeCharges.AddRange(unpaid, paid, before, manual);
            await db.SaveChangesAsync();
        }

        using var formScope = factory.Services.CreateScope();
        var directory = formScope.ServiceProvider.GetRequiredService<IMemberDirectoryService>();

        var form = await directory.GetLeaveFormAsync(member, leaveOn);

        Assert.NotNull(form);
        Assert.Equal(leaveOn, form.DefaultLeftOn);
        Assert.Equal(1, form.ChargesToCancel);
    }

    [Fact]
    public async Task GetRejoinAndMember_ReturnTheSummary_AndNullForSystemAccounts()
    {
        using var factory = CreateFactory();
        var left = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "baixa@example.org", firstName: "Jordi",
            number: 95, leftOn: new DateOnly(2026, 1, 1));

        using var scope = factory.Services.CreateScope();
        var directory = scope.ServiceProvider.GetRequiredService<IMemberDirectoryService>();

        var member = await directory.GetMemberAsync(left);
        Assert.Equal("Jordi", member!.FirstName);
        Assert.False(member.IsActive);

        var form = await directory.GetRejoinFormAsync(left);
        Assert.Equal(left, form!.Member.Id);
        Assert.Equal(form.Today, DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime));

        Assert.Null(await directory.GetMemberAsync(999_999));
    }
}
