using System.Globalization;
using System.Resources;
using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Ledger;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Asocia.Web.Resources.Banking;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Reconciliation;

// Deshacer no puede devolver a Unreviewed un movimiento que ya tiene
// categoria: quedaria sin revisar y clasificado a la vez. Los dos caminos
// que lo provocaban son la tira antigua de «No es cuota» y un POST
// manipulado sobre un gasto clasificado.
public sealed class UndoCategorizedTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    // Caso 1: un ingreso marcado «No es cuota» que ya se clasifico en
    // Contabilidad. El boton «Deshacer» de la tira antigua no lo toca.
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
            var ex = await Assert.ThrowsAsync<ReconciliationException>(() => service.UndoAsync(transactionId));
            Assert.Equal(ReconciliationErrorCode.AlreadyCategorized, ex.Code);
        }

        // La tira antigua sigue abierta en otra pestana: el POST de Deshacer
        // tampoco puede dejarlo a medias.
        var accountId = await AccountIdAsync(factory.Services);
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, 60m, BankTransactionStatus.Unreviewed,
            movement: "TRANSF AL SEU FAVOR", details: "QUOTA 2027 SOCI 12");
        var response = await ReconcileTestHelper.PostHtmxFormAsync(
            factory.CreateClient(),
            treasurerId,
            "/Banking/Reconcile?handler=Undo",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
                new("accountId", accountId.ToString()),
            });
        response.EnsureSuccessStatusCode();

        var transaction = await LedgerTestHelper.LoadTransactionAsync(factory.Services, transactionId);
        Assert.Equal(BankTransactionStatus.Categorized, transaction.Status);
        Assert.Equal(categoryId, transaction.CategoryId);
        Assert.Equal(treasurerId, transaction.ReviewedByMemberId);
    }

    // Caso 2: un gasto clasificado y un POST de Undo manipulado (los gastos
    // nunca salen en Revisar ingresos). Tampoco se deshace.
    [Fact]
    public async Task Undo_ClassifiedExpense_ThrowsAlreadyCategorized_AndKeepsCategory()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(factory.Services);
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -132.50m, movement: "REBUT", details: "ASSEGURANCA LOCAL");
        await ClassifyAsync(factory.Services, transactionId, categoryId, treasurerId);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IPaymentReconciliationService>();
            var ex = await Assert.ThrowsAsync<ReconciliationException>(() => service.UndoAsync(transactionId));
            Assert.Equal(ReconciliationErrorCode.AlreadyCategorized, ex.Code);
        }

        // POST manipulado: el gasto no esta en Revisar ingresos, pero la
        // accion tiene que rechazarlo igual y no tocar nada.
        var accountId = await AccountIdAsync(factory.Services);
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, 60m, BankTransactionStatus.Unreviewed,
            movement: "TRANSF AL SEU FAVOR", details: "QUOTA 2027 SOCI 12");
        var response = await ReconcileTestHelper.PostHtmxFormAsync(
            factory.CreateClient(),
            treasurerId,
            "/Banking/Reconcile?handler=Undo",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
                new("accountId", accountId.ToString()),
            });
        response.EnsureSuccessStatusCode();

        var transaction = await LedgerTestHelper.LoadTransactionAsync(factory.Services, transactionId);
        Assert.Equal(BankTransactionStatus.Categorized, transaction.Status);
        Assert.Equal(categoryId, transaction.CategoryId);
        Assert.NotNull(transaction.ReviewedByMemberId);
    }

    // El codigo nuevo tiene su texto en los dos idiomas.
    [Fact]
    public void AlreadyCategorizedError_HasSpanishAndCatalanText()
    {
        var resources = new ResourceManager(
            "Asocia.Web.Resources.Banking.BankingText", typeof(BankingText).Assembly);

        var spanish = resources.GetString(
            "Reconcile_Error_AlreadyCategorized", new CultureInfo("es"));
        var catalan = resources.GetString(
            "Reconcile_Error_AlreadyCategorized", new CultureInfo("ca"));

        Assert.Contains("Quita la categoría en Contabilidad", spanish, StringComparison.Ordinal);
        Assert.Contains("Treu la categoria a Comptabilitat", catalan, StringComparison.Ordinal);
    }

    private static async Task ClassifyAsync(
        IServiceProvider services, int transactionId, int categoryId, int reviewerId)
    {
        using var scope = services.CreateScope();
        var categorization = scope.ServiceProvider.GetRequiredService<ICategorizationService>();
        await categorization.ClassifyAsync(transactionId, categoryId, RuleScope.None, reviewerId);
    }

    private static async Task<int> AccountIdAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.BankAccounts.Select(a => a.Id).SingleAsync();
    }
}
