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
            member.Phone = "600111222";
            member.NationalId = "00000001R";
            member.Notes = "Nota inventada";
            originalNumber = member.MemberNumber!.Value;
            // Initial todavía tiene columnas que el modelo actual ya no
            // tiene (BirthDate y Address): se insertan con SQL crudo para
            // comprobar que al quitarlas no se pierde el resto de los datos.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO Members (MemberNumber, FirstName, LastName, Email, Phone, NationalId, BirthDate, Address, PreferredCulture, JoinedOn, LeftOn, LeaveReason, Notes, SecurityStamp, CreatedAtUtc, UpdatedAtUtc) VALUES ({member.MemberNumber}, {member.FirstName}, {member.LastName}, {member.Email}, {member.Phone}, {member.NationalId}, {"1980-05-02"}, {"Carrer Inventat 9, 08001 Barcelona"}, {member.PreferredCulture}, {member.JoinedOn}, {member.LeftOn}, {(object?)member.LeaveReason!.ToString()}, {member.Notes}, {member.SecurityStamp}, {member.CreatedAtUtc}, {member.UpdatedAtUtc})");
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
            // Quitar BirthDate y Address deja intacto el resto de la ficha.
            Assert.Equal("Marta", member.FirstName);
            Assert.NotNull(member.Email);
            Assert.Equal("600111222", member.Phone);
            Assert.Equal("00000001R", member.NationalId);
            Assert.Equal("Nota inventada", member.Notes);
            Assert.Equal(new DateOnly(2027, 1, 10), member.JoinedOn);
            var payment = await db.FeePayments.SingleAsync();
            Assert.Equal(60, payment.Amount);
            Assert.Null(payment.BankTransactionId);
            var migratedType = await db.FeeTypes.SingleAsync();
            Assert.Equal(10, migratedType.DueDay);
            Assert.Equal(5, migratedType.EarlyPaymentDays);
            Assert.Null(member.RecurringFeeTypeId);
        }
    }

    // La migración que quita BirthDate y Address conserva el resto de los
    // datos, y su Down vuelve a crear las dos columnas como nullable. Los
    // nombres de las migraciones se leen de la cadena: nunca fijos.
    [Fact]
    public async Task RemovedMemberColumns_KeepTheOtherData_AndDownRestoresColumns()
    {
        var options = new DbContextOptionsBuilder<AsociaDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_data.Path, "app.db")}")
            .Options;

        string previous;
        int memberId;
        using (var db = new AsociaDbContext(options))
        {
            var migrations = db.Database.GetMigrations().ToList();
            previous = migrations[^2];
            await db.GetService<IMigrator>().MigrateAsync(previous);

            var member = TestData.Member();
            member.Phone = "600111222";
            member.NationalId = "00000001R";
            member.Notes = "Nota inventada";
            db.Members.Add(member);
            await db.SaveChangesAsync();
            memberId = member.Id;
        }

        SqliteConnection.ClearAllPools();

        using (var db = new AsociaDbContext(options))
        {
            await db.GetService<IMigrator>().MigrateAsync();

            var member = await db.Members.SingleAsync(m => m.Id == memberId);
            Assert.Equal("Marta Puig Soler", member.FullName);
            Assert.NotNull(member.MemberNumber);
            Assert.NotNull(member.Email);
            Assert.Equal("600111222", member.Phone);
            Assert.Equal("00000001R", member.NationalId);
            Assert.Equal("Nota inventada", member.Notes);
            Assert.Equal(new DateOnly(2027, 1, 10), member.JoinedOn);
        }

        SqliteConnection.ClearAllPools();

        // Down: las columnas vuelven a existir y admiten NULL.
        using (var db = new AsociaDbContext(options))
        {
            await db.GetService<IMigrator>().MigrateAsync(previous);

            var columns = await db.Database
                .SqlQueryRaw<string>(
                    "SELECT name AS Value FROM pragma_table_info('Members') WHERE name IN ('BirthDate', 'Address')")
                .ToListAsync();
            Assert.Equal(2, columns.Count);
            var nulls = await db.Database
                .SqlQueryRaw<int>(
                    "SELECT COUNT(*) AS Value FROM Members WHERE BirthDate IS NULL AND Address IS NULL")
                .SingleAsync();
            Assert.Equal(1, nulls);
        }
    }
}
