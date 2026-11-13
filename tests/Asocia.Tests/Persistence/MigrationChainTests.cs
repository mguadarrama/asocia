using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;

namespace Asocia.Tests.Persistence;

// La cadena de migraciones llega hasta la ultima de GetMigrations() (tras
// AddMemberAlias) y una base de datos creada solo con Initial migra sin
// perder datos.
public sealed class MigrationChainTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task EmptyDatabase_MigratesToAddMissingForeignKeys_AndModelIsCurrent()
    {
        var options = new DbContextOptionsBuilder<AsociaDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_data.Path, "app.db")}")
            .Options;

        using var db = new AsociaDbContext(options);
        var initializer = new DatabaseInitializer(
            Options.Create(new AsociaOptions { DataPath = _data.Path }),
            TimeProvider.System);

        await initializer.InitializeAsync(db);

        var applied = await db.Database.GetAppliedMigrationsAsync();
        var expected = db.Database.GetMigrations().Last();
        Assert.Equal(expected, applied.Last());
        Assert.Contains(applied, id => id.EndsWith("_AddMissingForeignKeys", StringComparison.Ordinal));
        Assert.Contains(applied, id => id.EndsWith("_AddMemberAlias", StringComparison.Ordinal));
        Assert.False(db.Database.HasPendingModelChanges(), "el modelo no tiene cambios pendientes");
    }

    [Fact]
    public async Task DatabaseOnInitial_WithData_MigratesWithoutLosingData()
    {
        var options = new DbContextOptionsBuilder<AsociaDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_data.Path, "app.db")}")
            .Options;

        using (var db = new AsociaDbContext(options))
        {
            await db.GetService<IMigrator>().MigrateAsync("Initial");

            // El modelo EF actual ya tiene Members.Alias, que no existe en
            // Initial: el socio se inserta con SQL crudo (columnas de Initial)
            // en lugar de db.Members.Add, que intentaria escribir Alias.
            var member = TestData.Member();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO Members (MemberNumber, FirstName, LastName, Email, Phone, NationalId, BirthDate, Address, PreferredCulture, JoinedOn, LeftOn, LeaveReason, Notes, SecurityStamp, CreatedAtUtc, UpdatedAtUtc) VALUES ({member.MemberNumber}, {member.FirstName}, {member.LastName}, {member.Email}, {member.Phone}, {member.NationalId}, {member.BirthDate}, {member.Address}, {member.PreferredCulture}, {member.JoinedOn}, {member.LeftOn}, {(object?)member.LeaveReason!.ToString()}, {member.Notes}, {member.SecurityStamp}, {member.CreatedAtUtc}, {member.UpdatedAtUtc})");
            var memberId = await db.Database
                .SqlQueryRaw<int>("SELECT Id AS Value FROM Members WHERE MemberNumber = {0}", member.MemberNumber)
                .SingleAsync();

            var feeType = TestData.FeeType();
            db.FeeTypes.Add(feeType);
            await db.SaveChangesAsync();

            var charge = TestData.FeeCharge(memberId, feeType.Id);
            db.FeeCharges.Add(charge);
            await db.SaveChangesAsync();

            db.FeePayments.Add(TestData.FeePayment(charge.Id, charge.Amount));
            await db.SaveChangesAsync();
        }

        SqliteConnection.ClearAllPools();

        using (var db = new AsociaDbContext(options))
        {
            var initializer = new DatabaseInitializer(
                Options.Create(new AsociaOptions { DataPath = _data.Path }),
                TimeProvider.System);

            await initializer.InitializeAsync(db);

            var applied = await db.Database.GetAppliedMigrationsAsync();
            Assert.Contains(applied, id => id.EndsWith("_AddMissingForeignKeys", StringComparison.Ordinal));
            Assert.Contains(applied, id => id.EndsWith("_AddMemberAlias", StringComparison.Ordinal));

            var member = await db.Members.SingleAsync();
            Assert.Equal("Marta Puig Soler", member.FullName);
            Assert.Null(member.Alias);
            var payment = await db.FeePayments.SingleAsync();
            Assert.Equal(60, payment.Amount);
            Assert.Null(payment.BankTransactionId);
        }
    }
}
