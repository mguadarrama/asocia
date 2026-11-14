using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;

namespace Asocia.Tests.Persistence;

// La cadena de migraciones llega hasta la ultima de GetMigrations() y una
// base de datos creada solo con Initial migra sin perder datos.
public sealed class MigrationChainTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task EmptyDatabase_MigratesToLatest_AndModelIsCurrent()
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
        Assert.False(db.Database.HasPendingModelChanges(), "el modelo no tiene cambios pendientes");
    }

    [Fact]
    public async Task DatabaseOnInitial_WithData_MigratesWithoutLosingData()
    {
        var options = new DbContextOptionsBuilder<AsociaDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_data.Path, "app.db")}")
            .Options;

        int originalNumber;
        using (var db = new AsociaDbContext(options))
        {
            await db.GetService<IMigrator>().MigrateAsync("Initial");

            // El modelo EF actual ya tiene columnas que no existen en
            // Initial (Alias, CoHolderName, InvitedAtUtc, LastLoginAtUtc):
            // el socio se inserta con SQL crudo (columnas de Initial) en
            // lugar de db.Members.Add, que intentaria escribirlas.
            var member = TestData.Member();
            originalNumber = member.MemberNumber!.Value;
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO Members (MemberNumber, FirstName, LastName, Email, Phone, NationalId, BirthDate, Address, PreferredCulture, JoinedOn, LeftOn, LeaveReason, Notes, SecurityStamp, CreatedAtUtc, UpdatedAtUtc) VALUES ({member.MemberNumber}, {member.FirstName}, {member.LastName}, {member.Email}, {member.Phone}, {member.NationalId}, {member.BirthDate}, {member.Address}, {member.PreferredCulture}, {member.JoinedOn}, {member.LeftOn}, {(object?)member.LeaveReason!.ToString()}, {member.Notes}, {member.SecurityStamp}, {member.CreatedAtUtc}, {member.UpdatedAtUtc})");
            var memberId = await db.Database
                .SqlQueryRaw<int>(
                    "SELECT Id AS Value FROM Members WHERE MemberNumber = {0}",
                    member.MemberNumber!.Value)
                .SingleAsync();

            // Initial no tiene las columnas de la cuota mensual (DueDay y
            // EarlyPaymentDays): el tipo se inserta con SQL crudo, como el
            // socio, y al migrar coge los valores por defecto (10 y 5).
            var feeType = TestData.FeeType();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO FeeTypes (Name, Kind, Period, DefaultAmount, IsActive, Description) VALUES ({feeType.Name}, {feeType.Kind.ToString()}, {feeType.Period.ToString()}, {(long)(feeType.DefaultAmount * 100)}, {feeType.IsActive}, {feeType.Description})");
            var feeTypeId = await db.Database
                .SqlQueryRaw<int>("SELECT Id AS Value FROM FeeTypes WHERE Name = {0}", feeType.Name)
                .SingleAsync();

            var charge = TestData.FeeCharge(memberId, feeTypeId);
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
            Assert.Equal(db.Database.GetMigrations().Last(), applied.Last());

            var member = await db.Members.SingleAsync();
            Assert.Equal("Marta Puig Soler", member.FullName);
            // Los socios que ya existían conservan su número y no se
            // convierten en cuentas técnicas al migrar.
            Assert.Equal(originalNumber, member.MemberNumber);
            Assert.False(member.IsSystemAccount);
            Assert.Null(member.Alias);
            Assert.Null(member.CoHolderName);
            Assert.Null(member.InvitedAtUtc);
            Assert.Null(member.LastLoginAtUtc);
            var payment = await db.FeePayments.SingleAsync();
            Assert.Equal(60, payment.Amount);
            Assert.Null(payment.BankTransactionId);
            var migratedType = await db.FeeTypes.SingleAsync();
            Assert.Equal(10, migratedType.DueDay);
            Assert.Equal(5, migratedType.EarlyPaymentDays);
            Assert.Null(member.RecurringFeeTypeId);
        }
    }
}
