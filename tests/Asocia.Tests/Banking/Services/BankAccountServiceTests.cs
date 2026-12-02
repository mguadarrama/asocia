using Asocia.Core.Banking;
using Asocia.Infrastructure.Banking;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Services;

// IBankAccountService con SQLite real y datos inventados: lista enmascarada,
// ficha completa y cambio de nombre con sus códigos de error.
public sealed class BankAccountServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory()
    {
        var factory = new AsociaWebFactory(_data.Path);
        _ = factory.CreateClient();
        return factory;
    }

    private static async Task<int> SeedAccountAsync(
        IServiceProvider services, string displayName, string iban)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = TestData.BankAccount(displayName: displayName, iban: iban);
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();
        return account.Id;
    }

    [Fact]
    public async Task ListAsync_OrdersByName_AndMasksTheIban()
    {
        using var factory = CreateFactory();
        await SeedAccountAsync(factory.Services, "Cuenta corriente", "ES1111111111111111110001");
        await SeedAccountAsync(factory.Services, "Ahorro", "ES2222222222222222220002");

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IBankAccountService>();

        var accounts = await service.ListAsync();

        Assert.Equal(["Ahorro", "Cuenta corriente"], accounts.Select(a => a.DisplayName));
        Assert.DoesNotContain(accounts, a => a.MaskedIban.Contains("11111111", StringComparison.Ordinal));
        Assert.Equal(
            BankAccountDisplay.MaskIban("ES2222222222222222220002"),
            accounts[0].MaskedIban);
        Assert.Equal(
            BankAccountDisplay.MaskIban("ES1111111111111111110001"),
            accounts[1].MaskedIban);
    }

    [Fact]
    public async Task GetAsync_ReturnsFullIban_AndNullWhenMissing()
    {
        using var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory.Services, "Cuenta principal", "ES3333333333333333330003");

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IBankAccountService>();

        var details = await service.GetAsync(accountId);
        Assert.NotNull(details);
        Assert.Equal("ES3333333333333333330003", details.Iban);
        Assert.Equal("caixabank", details.ParserKey);
        Assert.Equal("Cuenta principal", details.DisplayName);

        Assert.Null(await service.GetAsync(accountId + 100));
    }

    [Fact]
    public async Task RenameAsync_TrimsAndSavesTheNewName()
    {
        using var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory.Services, "Cuenta principal", "ES4444444444444444440004");

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IBankAccountService>();
        await service.RenameAsync(new BankAccountRenameCommand(accountId, "  Cuenta del local  "));

        var details = await service.GetAsync(accountId);
        Assert.Equal("Cuenta del local", details!.DisplayName);
    }

    [Theory]
    [InlineData(null, BankAccountErrorCode.NameRequired)]
    [InlineData("   ", BankAccountErrorCode.NameRequired)]
    [InlineData("Nombre demasiado largo para una cuenta corriente de la asociacion que pasa de cien caracteres y no deberia guardarse nunca", BankAccountErrorCode.NameTooLong)]
    public async Task RenameAsync_InvalidName_ThrowsWithItsCode(
        string? name, BankAccountErrorCode expected)
    {
        using var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory.Services, "Cuenta principal", "ES5555555555555555550005");

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IBankAccountService>();

        var error = await Assert.ThrowsAsync<BankAccountException>(
            () => service.RenameAsync(new BankAccountRenameCommand(accountId, name)));
        Assert.Equal(expected, error.Code);

        var details = await service.GetAsync(accountId);
        Assert.Equal("Cuenta principal", details!.DisplayName);
    }

    [Fact]
    public async Task RenameAsync_MissingAccount_ThrowsAccountNotFound()
    {
        using var factory = CreateFactory();

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IBankAccountService>();

        var error = await Assert.ThrowsAsync<BankAccountException>(
            () => service.RenameAsync(new BankAccountRenameCommand(999, "Nombre")));
        Assert.Equal(BankAccountErrorCode.AccountNotFound, error.Code);
    }
}
