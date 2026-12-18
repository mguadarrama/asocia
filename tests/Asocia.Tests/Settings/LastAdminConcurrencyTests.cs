using System.Data.Common;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Fees;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Settings;

// Tarea 058: la comprobación de «último administrador» y la escritura van en
// la misma transacción de escritura (BEGIN IMMEDIATE), para que dos
// operaciones simultáneas no dejen la instalación sin administradores.
// Dos DbContext sobre el mismo fichero SQLite; el gate hace que, con el
// fallo, las dos operaciones lean antes de escribir.
public sealed class LastAdminConcurrencyTests : IDisposable
{
    private static readonly TimeSpan GateTimeout = TimeSpan.FromMilliseconds(300);

    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static AsociaDbContext Open(string dataPath, DbCommandInterceptor? gate = null)
    {
        var builder = new DbContextOptionsBuilder<AsociaDbContext>()
            .UseSqlite($"Data Source={Path.Combine(dataPath, "app.db")}");
        if (gate is not null)
        {
            builder.AddInterceptors(gate);
        }

        return new AsociaDbContext(builder.Options);
    }

    // Se dispara en la primera lectura de MemberRoles de cada operación.
    // Con el código antiguo, las dos operaciones leen «quedan 2» y después
    // escriben. Con la transacción inmediata, la segunda ni empieza a leer
    // hasta que la primera confirma.
    private sealed class MemberRolesReadGate(Barrier barrier) : DbCommandInterceptor
    {
        private int _signaled;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (Volatile.Read(ref _signaled) == 0
                && command.CommandText.Contains("MemberRoles", StringComparison.Ordinal)
                && Interlocked.Exchange(ref _signaled, 1) == 0)
            {
                barrier.SignalAndWait(GateTimeout);
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private static async Task<int> SeedMemberAsync(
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

    private static async Task<int> SeedSystemAccountAsync(
        AsociaWebFactory factory, string email)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var (account, error) = await SystemAccountService.CreateAsync(
            db, factory.Time, "Tecnic Inventat", email);
        Assert.Equal(SystemAccountError.None, error);
        return account!.Id;
    }

    private static async Task<int> CountActiveAdminsAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.MemberRoles.CountAsync(
            r => r.Role == AppRole.Admin
                && db.Members.Any(m => m.Id == r.MemberId && m.LeftOn == null));
    }

    [Fact]
    public async Task TwoRoleRemovals_Concurrently_LeaveOneAdmin()
    {
        using var factory = CreateFactory();
        _ = factory.CreateClient();
        var firstId = await SeedMemberAsync(factory.Services, "admina@example.org", AppRole.Admin);
        var secondId = await SeedMemberAsync(factory.Services, "adminb@example.org", AppRole.Admin);

        using var gate = new Barrier(2);
        using var dbA = Open(_data.Path, new MemberRolesReadGate(gate));
        using var dbB = Open(_data.Path, new MemberRolesReadGate(gate));
        var serviceA = CreateRoles(dbA, factory.Time);
        var serviceB = CreateRoles(dbB, factory.Time);

        var results = await Task.WhenAll(
            Task.Run(() => serviceA.SetRolesAsync(firstId, [AppRole.Secretary], firstId)),
            Task.Run(() => serviceB.SetRolesAsync(secondId, [AppRole.Secretary], secondId)));

        Assert.Contains(RoleAssignmentResult.LastAdmin, results);
        Assert.Equal(1, await CountActiveAdminsAsync(factory.Services));
    }

    [Fact]
    public async Task TwoLeaves_Concurrently_LeaveOneAdmin()
    {
        using var factory = CreateFactory();
        _ = factory.CreateClient();
        var firstId = await SeedMemberAsync(factory.Services, "admina@example.org", AppRole.Admin);
        var secondId = await SeedMemberAsync(factory.Services, "adminb@example.org", AppRole.Admin);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        using var gate = new Barrier(2);
        using var dbA = Open(_data.Path, new MemberRolesReadGate(gate));
        using var dbB = Open(_data.Path, new MemberRolesReadGate(gate));
        var serviceA = CreateRegistry(dbA, factory.Time);
        var serviceB = CreateRegistry(dbB, factory.Time);

        var results = await Task.WhenAll(
            Task.Run(() => serviceA.LeaveAsync(firstId, today, LeaveReason.Voluntary)),
            Task.Run(() => serviceB.LeaveAsync(secondId, today, LeaveReason.Voluntary)));

        Assert.Contains(MemberRuleCode.LastActiveAdmin, results);
        Assert.Equal(1, await CountActiveAdminsAsync(factory.Services));
    }

    [Fact]
    public async Task TwoSystemAccountDeactivations_Concurrently_LeaveOneAdmin()
    {
        using var factory = CreateFactory();
        _ = factory.CreateClient();
        var actorId = await SeedMemberAsync(factory.Services, "actor@example.org");
        var firstId = await SeedSystemAccountAsync(factory, "tecnic1@example.org");
        var secondId = await SeedSystemAccountAsync(factory, "tecnic2@example.org");

        using var gate = new Barrier(2);
        using var dbA = Open(_data.Path, new MemberRolesReadGate(gate));
        using var dbB = Open(_data.Path, new MemberRolesReadGate(gate));

        var results = await Task.WhenAll(
            Task.Run(() => SystemAccountService.SetActiveAsync(
                dbA, factory.Time, firstId, active: false, currentMemberId: actorId)),
            Task.Run(() => SystemAccountService.SetActiveAsync(
                dbB, factory.Time, secondId, active: false, currentMemberId: actorId)));

        Assert.Contains(SystemAccountError.LastAdmin, results);
        Assert.Equal(1, await CountActiveAdminsAsync(factory.Services));
    }

    [Fact]
    public async Task TwoSystemAccountDeletions_Concurrently_LeaveOneAdmin()
    {
        using var factory = CreateFactory();
        _ = factory.CreateClient();
        var firstId = await SeedSystemAccountAsync(factory, "tecnic1@example.org");
        var secondId = await SeedSystemAccountAsync(factory, "tecnic2@example.org");

        using var gate = new Barrier(2);
        using var dbA = Open(_data.Path, new MemberRolesReadGate(gate));
        using var dbB = Open(_data.Path, new MemberRolesReadGate(gate));

        var results = await Task.WhenAll(
            Task.Run(() => SystemAccountService.DeleteAsync(dbA, firstId, int.MaxValue)),
            Task.Run(() => SystemAccountService.DeleteAsync(dbB, secondId, int.MaxValue)));

        Assert.Contains(SystemAccountError.LastAdmin, results);
        Assert.Equal(1, await CountActiveAdminsAsync(factory.Services));
    }

    // Los casos de uso de Core con sus adaptadores EF sobre el mismo
    // contexto, como los monta el contenedor en un scope.
    private static MemberRegistryService CreateRegistry(
        AsociaDbContext db, TimeProvider time) =>
        new(
            new EfMemberRepository(db),
            new EfUnitOfWork(db),
            time,
            new SettingsAssociationClock(
                time, new DefaultAssociationSettingsProvider(new ConfigurationBuilder().Build())),
            CreateRoles(db, time),
            new EfMemberFeeMaintenance(db, new FeeChargeService(db, time)),
            new NoEmailChangeNotifier(),
            new SystemAccountManager(
                new EfMemberRepository(db), new EfMemberRoleRepository(db), new EfUnitOfWork(db), time));

    private static RoleAssignmentService CreateRoles(AsociaDbContext db, TimeProvider time) =>
        new(
            new EfMemberRoleRepository(db),
            new EfMemberRepository(db),
            new EfUnitOfWork(db),
            new RoleAssignmentQueryService(db),
            time);

    private sealed class NoEmailChangeNotifier : IMemberEmailChangeNotifier
    {
        public Task NotifyAsync(Member member, string oldEmail, CancellationToken ct = default) =>
            Task.CompletedTask;
    }
}
