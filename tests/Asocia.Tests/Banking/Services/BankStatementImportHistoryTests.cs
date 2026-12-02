using Asocia.Core.Banking;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Services;

// Historial de importaciones a través de IBankStatementImporter: orden, quién
// la hizo y los contadores de cada fichero. Datos inventados.
public sealed class BankStatementImportHistoryTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory()
    {
        var factory = new AsociaWebFactory(_data.Path);
        _ = factory.CreateClient();
        return factory;
    }

    private static async Task SeedImportsAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var account = TestData.BankAccount(displayName: "Cuenta principal");
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();

        var member = TestData.Member(firstName: "Laia", lastName: "Font Vidal", email: "laia@example.org");
        db.Members.Add(member);
        await db.SaveChangesAsync();

        var older = new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = "gener.xls",
            FileSha256 = "aaaa",
            ImportedAtUtc = new DateTime(2027, 2, 1, 9, 0, 0, DateTimeKind.Utc),
            ImportedByMemberId = null,
            TotalRows = 10,
            NewRows = 8,
            DuplicateRows = 1,
            SkippedBeforeDate = 1,
            SkippedAfterDate = 0,
        };
        var newer = new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = "febrer.xls",
            FileSha256 = "bbbb",
            ImportedAtUtc = new DateTime(2027, 3, 1, 9, 0, 0, DateTimeKind.Utc),
            ImportedByMemberId = member.Id,
            TotalRows = 15,
            NewRows = 12,
            DuplicateRows = 2,
            SkippedBeforeDate = 0,
            SkippedAfterDate = 1,
        };
        db.BankStatementImports.AddRange(older, newer);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task ListImportsAsync_ReturnsNewestFirst_WithNameAccountAndCounters()
    {
        using var factory = CreateFactory();
        await SeedImportsAsync(factory.Services);

        using var scope = factory.Services.CreateScope();
        var importer = scope.ServiceProvider.GetRequiredService<IBankStatementImporter>();

        var rows = await importer.ListImportsAsync();

        Assert.Equal(2, rows.Count);
        Assert.Equal("febrer.xls", rows[0].FileName);
        Assert.Equal("Laia Font Vidal", rows[0].ImportedBy);
        Assert.Equal("Cuenta principal", rows[0].Account);
        Assert.Equal(15, rows[0].TotalRows);
        Assert.Equal(12, rows[0].NewRows);
        Assert.Equal(2, rows[0].DuplicateRows);
        Assert.Equal(1, rows[0].SkippedAfterDate);
        Assert.Equal(new DateTime(2027, 3, 1, 9, 0, 0, DateTimeKind.Utc), rows[0].ImportedAtUtc);

        Assert.Equal("gener.xls", rows[1].FileName);
        Assert.Null(rows[1].ImportedBy);
        Assert.Equal(1, rows[1].DuplicateRows);
        Assert.Equal(1, rows[1].SkippedBeforeDate);
    }

    [Fact]
    public async Task ListImportsAsync_WithoutImports_ReturnsEmpty()
    {
        using var factory = CreateFactory();

        using var scope = factory.Services.CreateScope();
        var importer = scope.ServiceProvider.GetRequiredService<IBankStatementImporter>();

        Assert.Empty(await importer.ListImportsAsync());
    }
}
