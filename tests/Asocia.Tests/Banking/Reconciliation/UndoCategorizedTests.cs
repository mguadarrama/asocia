using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Ledger;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Reconciliation;

// Deshacer no puede devolver a «sin revisar» un movimiento que ya tiene
// categoría: quedaría sin revisar y clasificado a la vez. Vale para ingresos
// y para gastos, y la categoría se conserva. Datos inventados.
public sealed class UndoCategorizedTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task Undo_ClassifiedIncome_ThrowsAlreadyCategorized_AndKeepsCategory()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Donativos", kind: LedgerCategoryKind.Income);
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, 25m, BankTransactionStatus.NotAFee,
            movement: "TRANSFER", details: "DONATIU");
        await ClassifyAsync(factory.Services, transactionId, categoryId, treasurerId);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IPaymentReconciliationService>();
            var exception = await Assert.ThrowsAsync<ReconciliationException>(
                () => service.UndoAsync(transactionId));
            Assert.Equal(ReconciliationErrorCode.AlreadyCategorized, exception.Code);
        }

        var transaction = await LedgerTestHelper.LoadTransactionAsync(factory.Services, transactionId);
        Assert.Equal(BankTransactionStatus.Categorized, transaction.Status);
        Assert.Equal(categoryId, transaction.CategoryId);
        Assert.Equal(treasurerId, transaction.ReviewedByMemberId);
    }

    [Fact]
    public async Task Undo_ClassifiedExpense_ThrowsAlreadyCategorized_AndKeepsCategory()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Seguros", kind: LedgerCategoryKind.Expense);
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -132.50m, movement: "REBUT", details: "ASSEGURANCA LOCAL");
        await ClassifyAsync(factory.Services, transactionId, categoryId, treasurerId);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IPaymentReconciliationService>();
            var exception = await Assert.ThrowsAsync<ReconciliationException>(
                () => service.UndoAsync(transactionId));
            Assert.Equal(ReconciliationErrorCode.AlreadyCategorized, exception.Code);
        }

        var transaction = await LedgerTestHelper.LoadTransactionAsync(factory.Services, transactionId);
        Assert.Equal(BankTransactionStatus.Categorized, transaction.Status);
        Assert.Equal(categoryId, transaction.CategoryId);
        Assert.NotNull(transaction.ReviewedByMemberId);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(0, await db.FeePayments.CountAsync());
        }
    }

    private static async Task ClassifyAsync(
        IServiceProvider services, int transactionId, int categoryId, int reviewerId)
    {
        using var scope = services.CreateScope();
        var categorization = scope.ServiceProvider.GetRequiredService<ICategorizationService>();
        await categorization.ClassifyAsync(transactionId, categoryId, RuleScope.None, reviewerId);
    }
}
