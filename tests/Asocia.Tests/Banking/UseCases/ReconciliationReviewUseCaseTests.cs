using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Core.Members;

namespace Asocia.Tests.Banking.UseCases;

// ReconciliationReviewService de Core (la confirmación de Revisar ingresos)
// con repositorios falsos y los casos de uso reales de conciliación y de
// cuotas mensuales. ReconciliationReviewServiceTests,
// MonthlyReconciliationTests y las pruebas de la API lo prueban contra
// SQLite.
public sealed class ReconciliationReviewUseCaseTests
{
    private readonly BankingWorld _world = new();

    [Fact]
    public async Task Reads_AreForwardedToTheReadPort()
    {
        var service = _world.ReconciliationReview();

        _ = await service.LoadAsync(1, 2);
        _ = await service.SearchMembersAsync(1, 2, 3, "marta");
        _ = await service.GetDoneAsync(4);

        Assert.Equal(["load:1:2", "search:1:2:3:marta", "done:4"], _world.ReviewQueries.Calls);
    }

    [Fact]
    public async Task Confirm_WithoutMonthlyFee_UsesTheGivenChargesAndExtras_InOneTransaction()
    {
        var spy = new SpyReconciliation(_world);
        _world.Fees.Members.AddMember(5);
        _world.Movements.AddTransaction(1, 40m);

        await _world.ReconciliationReview(spy).ConfirmAsync(Command(5, [11, 12], extras: [12, 13]));

        var call = Assert.Single(spy.Calls);
        Assert.Equal([11, 12, 13], call.ChargeIds);
        Assert.True(call.InTransaction);
        Assert.True(call.LearnAlias);
        Assert.Equal(9, call.Reviewer);
        Assert.Equal(1, _world.UnitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task Confirm_WithoutMonthlyFeeAndWithoutCharges_IsRejected()
    {
        _world.Fees.Members.AddMember(5);
        _world.Movements.AddTransaction(1, 40m);

        var error = await Assert.ThrowsAsync<ReconciliationException>(
            () => _world.ReconciliationReview().ConfirmAsync(Command(5, [])));

        Assert.Equal(ReconciliationErrorCode.NoChargesGiven, error.Code);
        Assert.Equal(0, _world.UnitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task Confirm_UnknownMovement_IsNotFound()
    {
        var error = await Assert.ThrowsAsync<ReconciliationException>(
            () => _world.ReconciliationReview().ConfirmAsync(Command(5, [1])));

        Assert.Equal(ReconciliationErrorCode.TransactionNotFound, error.Code);
    }

    [Fact]
    public async Task Confirm_InactiveMonthlyType_CountsAsNoMonthlyFee()
    {
        var spy = new SpyReconciliation(_world);
        _world.Fees.FeeTypes.AddType(1, active: false);
        _world.Fees.Members.AddMember(5).RecurringFeeTypeId = 1;
        _world.Movements.AddTransaction(1, 40m);

        await _world.ReconciliationReview(spy).ConfirmAsync(Command(5, [21]));

        Assert.Equal([21], Assert.Single(spy.Calls).ChargeIds);
    }

    [Fact]
    public async Task Confirm_WithMonthlyFee_CreatesTheChosenMonth_AndPaysItWithTheExtras()
    {
        _world.Fees.FeeTypes.AddType(1, amount: 60m);
        var member = MonthlyMember(5, new DateOnly(2027, 1, 1));
        var extra = _world.Fees.Charge(member.Id, amount: 10m, feeTypeId: 2);
        var transaction = _world.Movements.AddTransaction(1, 70m, date: new DateOnly(2027, 3, 10));

        await _world.ReconciliationReview().ConfirmAsync(
            Command(member.Id, [], chosenMonth: new DateOnly(2027, 2, 17), extras: [extra.Id]));

        var february = Assert.Single(_world.Fees.Charges.Charges, c => c.PeriodStart == new DateOnly(2027, 2, 1));
        Assert.True(february.IsRecurring);
        Assert.Equal(60m, february.PaidAmount());
        Assert.Equal(10m, extra.PaidAmount());
        Assert.Equal(BankTransactionStatus.Matched, transaction.Status);
        Assert.Equal(1, _world.UnitOfWork.TransactionsBegun);
        Assert.Equal(1, _world.UnitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task Confirm_WithMonthlyFeeAndNoChosenMonth_UsesTheSuggestedMonth()
    {
        _world.Fees.FeeTypes.AddType(1, amount: 60m, earlyPaymentDays: 0);
        var member = MonthlyMember(5, new DateOnly(2027, 1, 1));
        _world.Movements.AddTransaction(1, 60m, date: new DateOnly(2027, 3, 10));

        await _world.ReconciliationReview().ConfirmAsync(Command(member.Id, []));

        var march = Assert.Single(_world.Fees.Charges.Charges, c => c.PeriodStart == new DateOnly(2027, 3, 1));
        Assert.Equal(60m, march.PaidAmount());
    }

    [Fact]
    public async Task Confirm_MonthOutsideMembership_IsRejected_WithoutCommitting()
    {
        _world.Fees.FeeTypes.AddType(1, amount: 60m);
        var member = MonthlyMember(5, new DateOnly(2027, 3, 1));
        _world.Movements.AddTransaction(1, 60m, date: new DateOnly(2027, 3, 10));

        await Assert.ThrowsAsync<FeeChargeOutsideMembershipException>(
            () => _world.ReconciliationReview().ConfirmAsync(
                Command(member.Id, [], chosenMonth: new DateOnly(2027, 1, 1))));

        Assert.Equal(0, _world.UnitOfWork.TransactionsCommitted);
        Assert.Empty(_world.Fees.Charges.Charges);
    }

    [Fact]
    public async Task Confirm_PaymentFails_DoesNotCommitTheCreatedMonth()
    {
        _world.Fees.FeeTypes.AddType(1, amount: 60m);
        var member = MonthlyMember(5, new DateOnly(2027, 1, 1));
        _world.Movements.AddTransaction(1, 65m, date: new DateOnly(2027, 3, 10));

        await Assert.ThrowsAsync<FeeOverpaymentException>(
            () => _world.ReconciliationReview().ConfirmAsync(
                Command(member.Id, [], chosenMonth: new DateOnly(2027, 3, 1))));

        Assert.Equal(1, _world.UnitOfWork.TransactionsBegun);
        Assert.Equal(0, _world.UnitOfWork.TransactionsCommitted);
    }

    private Member MonthlyMember(int id, DateOnly joinedOn)
    {
        var member = _world.Fees.Members.AddMember(id, joinedOn: joinedOn);
        member.RecurringFeeTypeId = 1;
        return member;
    }

    private static ReconcileConfirmCommand Command(
        int memberId, IReadOnlyList<int> chargeIds, DateOnly? chosenMonth = null, IReadOnlyList<int>? extras = null) =>
        new(1, memberId, chargeIds, chosenMonth, extras ?? [], LearnAlias: true, AllowOverpayment: false, ReviewerMemberId: 9);

    private sealed class SpyReconciliation(BankingWorld world) : IPaymentReconciliationService
    {
        public List<(IReadOnlyList<int> ChargeIds, bool LearnAlias, int Reviewer, bool InTransaction)> Calls { get; } = [];

        public Task ConfirmAsync(
            int transactionId,
            int memberId,
            IReadOnlyList<int> chargeIds,
            bool learnAlias,
            int confirmedByMemberId,
            bool allowOverpayment = false,
            CancellationToken ct = default)
        {
            Calls.Add((chargeIds, learnAlias, confirmedByMemberId, world.UnitOfWork.InTransaction));
            return Task.CompletedTask;
        }

        public Task<ReconciliationBulkResult> ConfirmAllAsync(
            int bankAccountId, double minScore, int confirmedByMemberId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task MarkNotAFeeAsync(int transactionId, int reviewedByMemberId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task IgnoreAsync(int transactionId, int reviewedByMemberId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task UndoAsync(int transactionId, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
