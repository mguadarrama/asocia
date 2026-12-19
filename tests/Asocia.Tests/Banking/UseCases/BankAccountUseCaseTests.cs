using Asocia.Core.Banking;

namespace Asocia.Tests.Banking.UseCases;

// BankAccountService de Core con repositorios falsos. BankAccountServiceTests
// y las pruebas de la API lo prueban contra SQLite.
public sealed class BankAccountUseCaseTests
{
    private readonly BankingWorld _world = new();

    [Fact]
    public async Task Rename_TrimsAndSaves()
    {
        var account = _world.Accounts.AddAccount(1);

        await _world.BankAccountService().RenameAsync(new BankAccountRenameCommand(1, "  Compte de cuotes  "));

        Assert.Equal("Compte de cuotes", account.DisplayName);
        Assert.Equal(1, _world.UnitOfWork.SaveCount);
    }

    [Theory]
    [InlineData(null, BankAccountErrorCode.NameRequired)]
    [InlineData("   ", BankAccountErrorCode.NameRequired)]
    public async Task Rename_EmptyName_IsRejected(string? name, BankAccountErrorCode expected)
    {
        var account = _world.Accounts.AddAccount(1, name: "Abans");

        var error = await Assert.ThrowsAsync<BankAccountException>(
            () => _world.BankAccountService().RenameAsync(new BankAccountRenameCommand(1, name)));

        Assert.Equal(expected, error.Code);
        Assert.Equal("Abans", account.DisplayName);
        Assert.Equal(0, _world.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Rename_TooLong_IsRejected_ButExactly100IsAccepted()
    {
        var account = _world.Accounts.AddAccount(1);
        var service = _world.BankAccountService();

        var error = await Assert.ThrowsAsync<BankAccountException>(
            () => service.RenameAsync(new BankAccountRenameCommand(1, new string('a', 101))));
        Assert.Equal(BankAccountErrorCode.NameTooLong, error.Code);

        await service.RenameAsync(new BankAccountRenameCommand(1, new string('b', 100)));
        Assert.Equal(100, account.DisplayName.Length);
    }

    [Fact]
    public async Task Rename_UnknownAccount_IsNotFound()
    {
        var error = await Assert.ThrowsAsync<BankAccountException>(
            () => _world.BankAccountService().RenameAsync(new BankAccountRenameCommand(99, "Nom")));

        Assert.Equal(BankAccountErrorCode.AccountNotFound, error.Code);
    }

    [Fact]
    public async Task Reads_AreForwardedToTheReadPort()
    {
        var service = _world.BankAccountService();

        _ = await service.ListAsync();
        _ = await service.GetAsync(3);

        Assert.Equal(["list", "get:3"], _world.AccountQueries.Calls);
    }
}
