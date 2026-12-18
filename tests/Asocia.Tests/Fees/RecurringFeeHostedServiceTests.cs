using Asocia.Core.Common;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Fees;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Asocia.Tests.Fees;

// El servicio que genera cuotas cada día calcula «hoy» con la zona horaria
// de la asociación, no con la fecha UTC.
public sealed class RecurringFeeHostedServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task RunOnce_UsesAssociationLocalDate()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 6, 30, 22, 30, 0, TimeSpan.Zero));
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(time);
        services.AddDbContext<AsociaDbContext>(
            options => options.UseSqlite($"Data Source={Path.Combine(_data.Path, "app.db")}"));
        services.AddScoped<IRecurringFeeService, RecurringFeeService>();

        // El caso de uso de Core necesita sus adaptadores EF (tarea 273).
        services.AddScoped<IFeeChargeRepository, EfFeeChargeRepository>();
        services.AddScoped<IFeeTypeRepository, EfFeeTypeRepository>();
        services.AddScoped<IMemberRepository, EfMemberRepository>();
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddSingleton<IAssociationSettingsProvider>(
            new DefaultAssociationSettingsProvider(new ConfigurationBuilder().Build()));
        services.AddLogging();

        using var provider = services.BuildServiceProvider();

        int memberId;
        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            await db.Database.MigrateAsync();

            var feeType = TestData.FeeType(
                name: "Cuota mensual", kind: FeeKind.Periodic,
                period: FeePeriod.Monthly, defaultAmount: 30);
            db.FeeTypes.Add(feeType);
            await db.SaveChangesAsync();

            memberId = await MembersTestHelper.SeedMemberAsync(
                provider, email: "socia.local@example.org", number: 5,
                joinedOn: new DateOnly(2026, 1, 10));
            var member = (await db.Members.FindAsync(memberId))!;
            member.RecurringFeeTypeId = feeType.Id;
            await db.SaveChangesAsync();
        }

        var hosted = new RecurringFeeHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            time,
            NullLogger<RecurringFeeHostedService>.Instance);

        await hosted.RunOnceAsync(CancellationToken.None);

        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            // A las 22:30 UTC del 30 de junio ya es 1 de julio en Madrid:
            // el generador llega hasta el mes siguiente (agosto de 2026).
            Assert.True(await db.FeeCharges.AnyAsync(
                c => c.MemberId == memberId && c.PeriodStart == new DateOnly(2026, 8, 1)));
            Assert.True(await db.FeeCharges.AnyAsync(
                c => c.MemberId == memberId && c.PeriodStart == new DateOnly(2026, 7, 1)));
        }
    }
}
