using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Core.Members;

namespace Asocia.Tests.Banking.UseCases;

// PaymentReconciliationService de Core con repositorios falsos y los casos
// de uso reales de Fees (pagos, recibos y cuotas mensuales) sobre sus fakes.
// PaymentReconciliationTests, MonthlyReconciliationTests,
// MemberAliasReconcileTests, UndoCategorizedTests y las pruebas de la API lo
// prueban contra SQLite.
public sealed class PaymentReconciliationUseCaseTests
{
    private readonly BankingWorld _world = new();

    [Fact]
    public async Task Confirm_SplitsTheAmountInOrder_MarksMatched_AndIssuesReceipts_InOneTransaction()
    {
        var member = Member(5, "Marta", "Puig Inventat");
        var first = _world.Fees.Charge(member.Id, amount: 20m);
        var second = _world.Fees.Charge(member.Id, amount: 30m);
        var transaction = _world.Movements.AddTransaction(1, 50m);

        await _world.Reconciliation().ConfirmAsync(1, member.Id, [first.Id, second.Id], false, 9);

        Assert.Equal(20m, Assert.Single(first.Payments).Amount);
        Assert.Equal(30m, Assert.Single(second.Payments).Amount);
        Assert.All(first.Payments.Concat(second.Payments), p =>
        {
            Assert.Equal(1, p.BankTransactionId);
            Assert.Equal(PaymentMethod.BankTransfer, p.Method);
            Assert.Equal(transaction.BookingDate, p.PaidOn);
            Assert.Equal(9, p.RecordedByMemberId);
        });
        Assert.Equal(BankTransactionStatus.Matched, transaction.Status);
        Assert.Equal(9, transaction.ReviewedByMemberId);
        Assert.Equal(_world.Time.GetUtcNow().UtcDateTime, transaction.ReviewedAtUtc);
        Assert.Equal(2, _world.Fees.Receipts.Receipts.Count(r => r.Status == ReceiptStatus.Issued));
        Assert.Equal(1, _world.UnitOfWork.TransactionsBegun);
        Assert.Equal(1, _world.UnitOfWork.TransactionsCommitted);
        Assert.Equal(1, _world.Fees.Charges.ListByIdsCalls);
        Assert.Equal(0, _world.Clock.Calls);
    }

    [Fact]
    public async Task Confirm_LeftoverWithoutPermission_IsOverpayment_AndNothingIsPaid()
    {
        var member = Member(5);
        var charge = _world.Fees.Charge(member.Id, amount: 20m);
        var transaction = _world.Movements.AddTransaction(1, 25m);

        var error = await Assert.ThrowsAsync<FeeOverpaymentException>(
            () => _world.Reconciliation().ConfirmAsync(1, member.Id, [charge.Id], false, 9));

        Assert.Empty(charge.Payments);
        Assert.Equal(BankTransactionStatus.Unreviewed, transaction.Status);
        Assert.Equal(0, _world.UnitOfWork.TransactionsCommitted);
        Assert.NotNull(error);
    }

    [Fact]
    public async Task Confirm_LeftoverWithPermission_GoesToTheLastCharge()
    {
        var member = Member(5);
        var first = _world.Fees.Charge(member.Id, amount: 20m);
        var last = _world.Fees.Charge(member.Id, amount: 20m);
        _world.Movements.AddTransaction(1, 45m);

        await _world.Reconciliation().ConfirmAsync(1, member.Id, [first.Id, last.Id], false, 9, allowOverpayment: true);

        Assert.Equal(20m, first.PaidAmount());
        Assert.Equal(25m, last.PaidAmount());
    }

    [Fact]
    public async Task Confirm_ValidatesTransactionMemberAndChargesBeforeWriting()
    {
        var member = Member(5);
        var other = Member(6);
        var otherCharge = _world.Fees.Charge(other.Id);
        var cancelled = _world.Fees.Charge(member.Id);
        cancelled.CancelledAtUtc = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var paid = _world.Fees.Charge(member.Id, 20m, 1, null, false, 20m);
        var pending = _world.Fees.Charge(member.Id, amount: 20m);
        var extra = _world.Fees.Charge(member.Id, amount: 20m);
        _world.Movements.AddTransaction(1, 20m);
        _world.Movements.AddTransaction(2, -20m);
        _world.Movements.AddTransaction(3, 20m, BankTransactionStatus.Ignored);
        var service = _world.Reconciliation();

        await AssertCode(ReconciliationErrorCode.TransactionNotFound, () => service.ConfirmAsync(99, member.Id, [pending.Id], false, 9));
        await AssertCode(ReconciliationErrorCode.TransactionNotIncome, () => service.ConfirmAsync(2, member.Id, [pending.Id], false, 9));
        await AssertCode(ReconciliationErrorCode.TransactionAlreadyReviewed, () => service.ConfirmAsync(3, member.Id, [pending.Id], false, 9));
        await AssertCode(ReconciliationErrorCode.MemberNotFound, () => service.ConfirmAsync(1, 404, [pending.Id], false, 9));
        await AssertCode(ReconciliationErrorCode.NoChargesGiven, () => service.ConfirmAsync(1, member.Id, [], false, 9));
        await AssertCode(ReconciliationErrorCode.ChargeNotFound, () => service.ConfirmAsync(1, member.Id, [pending.Id, 12345], false, 9));
        await AssertCode(ReconciliationErrorCode.ChargeOfAnotherMember, () => service.ConfirmAsync(1, member.Id, [otherCharge.Id], false, 9));
        await AssertCode(ReconciliationErrorCode.ChargeCancelled, () => service.ConfirmAsync(1, member.Id, [cancelled.Id], false, 9));
        await AssertCode(ReconciliationErrorCode.ChargeAlreadyPaid, () => service.ConfirmAsync(1, member.Id, [paid.Id], false, 9));
        await AssertCode(ReconciliationErrorCode.ChargesExceedAmount, () => service.ConfirmAsync(1, member.Id, [pending.Id, extra.Id], false, 9));

        Assert.Empty(pending.Payments);
        Assert.Empty(extra.Payments);
        Assert.Equal(0, _world.UnitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task Confirm_LearnAlias_SavesTheSenderTextOnce()
    {
        var member = Member(5, "Marta", "Puig Inventat");
        var first = _world.Fees.Charge(member.Id, amount: 20m);
        var second = _world.Fees.Charge(member.Id, amount: 20m);
        _world.Movements.AddTransaction(1, 20m, movement: "JOAN VILA INVENTAT", details: "QUOTA");
        _world.Movements.AddTransaction(2, 20m, movement: "JOAN VILA INVENTAT", details: "QUOTA");
        var service = _world.Reconciliation();

        await service.ConfirmAsync(1, member.Id, [first.Id], true, 9);
        await service.ConfirmAsync(2, member.Id, [second.Id], true, 9);

        var alias = Assert.Single(_world.Fees.Members.PayerAliases);
        Assert.Equal(member.Id, alias.MemberId);
        Assert.Equal("joan vila inventat", alias.Text);
    }

    [Fact]
    public async Task ConfirmAll_ConfirmsDecisiveSuggestions_AndSkipsAmbiguousOnes()
    {
        var marta = Member(5, "Marta", "Puig Inventat");
        var martaCharge = _world.Fees.Charge(marta.Id, amount: 60m);
        var anna = Member(6, "Anna", "Roca Inventada");
        var twin = Member(7, "Anna", "Roca Inventada");
        _world.Fees.Charge(anna.Id, amount: 60m);
        _world.Fees.Charge(twin.Id, amount: 60m);
        var decisive = _world.Movements.AddTransaction(1, 60m, details: "MARTA PUIG INVENTAT");
        var ambiguous = _world.Movements.AddTransaction(2, 60m, details: "ANNA ROCA INVENTADA");
        var otherAccount = _world.Movements.AddTransaction(3, 60m, details: "MARTA PUIG INVENTAT", bankAccountId: 2);

        var result = await _world.Reconciliation().ConfirmAllAsync(1, ReconcileRules.DefaultMinScore, 9);

        Assert.Equal(new ReconciliationBulkResult(1, 1), result);
        Assert.Equal(BankTransactionStatus.Matched, decisive.Status);
        Assert.Equal(1, Assert.Single(martaCharge.Payments).BankTransactionId);
        Assert.Equal(BankTransactionStatus.Unreviewed, ambiguous.Status);
        Assert.Equal(BankTransactionStatus.Unreviewed, otherAccount.Status);
        Assert.Equal([_world.Clock.Today], _world.Candidates.Calls);
        Assert.False(_world.Clock.CalledInsideTransaction);
        Assert.Equal(1, _world.UnitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task ConfirmAll_DiscountsWhatTheBatchAlreadyAssigned()
    {
        var marta = Member(5, "Marta", "Puig Inventat");
        var charge = _world.Fees.Charge(marta.Id, amount: 60m);
        var paid = _world.Movements.AddTransaction(1, 60m, details: "MARTA PUIG INVENTAT", date: new DateOnly(2027, 3, 1));
        var second = _world.Movements.AddTransaction(2, 60m, details: "MARTA PUIG INVENTAT", date: new DateOnly(2027, 3, 2));

        var result = await _world.Reconciliation().ConfirmAllAsync(1, ReconcileRules.DefaultMinScore, 9);

        Assert.Equal(new ReconciliationBulkResult(1, 1), result);
        Assert.Equal(BankTransactionStatus.Matched, paid.Status);
        Assert.Equal(BankTransactionStatus.Unreviewed, second.Status);
        Assert.Equal(60m, charge.PaidAmount());
    }

    [Fact]
    public async Task ConfirmAll_WithMonthlyFee_CreatesTheSuggestedMonthAndPaysIt()
    {
        _world.Fees.FeeTypes.AddType(1, amount: 60m, earlyPaymentDays: 0);
        var marta = Member(5, "Marta", "Puig Inventat");
        marta.RecurringFeeTypeId = 1;
        marta.JoinedOn = new DateOnly(2027, 3, 1);
        var transaction = _world.Movements.AddTransaction(
            1, 60m, details: "MARTA PUIG INVENTAT", date: new DateOnly(2027, 3, 15));

        var result = await _world.Reconciliation().ConfirmAllAsync(1, ReconcileRules.DefaultMinScore, 9);

        Assert.Equal(new ReconciliationBulkResult(1, 0), result);
        Assert.Equal(BankTransactionStatus.Matched, transaction.Status);
        var march = Assert.Single(_world.Fees.Charges.Charges,
            c => c.MemberId == marta.Id && c.PeriodStart == new DateOnly(2027, 3, 1));
        Assert.Equal(60m, march.PaidAmount());
    }

    [Fact]
    public async Task MarkNotAFee_AndIgnore_ReviewOnlyUnreviewedIncomes()
    {
        var notAFee = _world.Movements.AddTransaction(1, 30m);
        var ignored = _world.Movements.AddTransaction(2, 30m);
        _world.Movements.AddTransaction(3, -30m);
        var service = _world.Reconciliation();

        await service.MarkNotAFeeAsync(1, 9);
        await service.IgnoreAsync(2, 8);

        Assert.Equal(BankTransactionStatus.NotAFee, notAFee.Status);
        Assert.Equal(9, notAFee.ReviewedByMemberId);
        Assert.Equal(BankTransactionStatus.Ignored, ignored.Status);
        Assert.Equal(8, ignored.ReviewedByMemberId);
        await AssertCode(ReconciliationErrorCode.TransactionAlreadyReviewed, () => service.IgnoreAsync(1, 9));
        await AssertCode(ReconciliationErrorCode.TransactionNotIncome, () => service.MarkNotAFeeAsync(3, 9));
    }

    [Fact]
    public async Task Undo_RemovesTheBankPayments_CancelsReceipts_AndForgetsTheUnusedAlias()
    {
        var member = Member(5, "Marta", "Puig Inventat");
        var charge = _world.Fees.Charge(member.Id, amount: 20m);
        var keep = _world.Fees.Charge(member.Id, amount: 20m);
        var transaction = _world.Movements.AddTransaction(1, 20m, movement: "JOAN VILA INVENTAT", details: "QUOTA");
        var service = _world.Reconciliation();
        await service.ConfirmAsync(1, member.Id, [charge.Id], true, 9);
        await _world.Fees.FeeChargeService().RecordPaymentAsync(keep.Id, 20m, new DateOnly(2027, 3, 3), PaymentMethod.Cash);
        Assert.Single(_world.Fees.Members.PayerAliases);

        await service.UndoAsync(1);

        Assert.Empty(charge.Payments);
        Assert.Single(keep.Payments);
        Assert.Equal(BankTransactionStatus.Unreviewed, transaction.Status);
        Assert.Null(transaction.ReviewedByMemberId);
        Assert.Null(transaction.ReviewedAtUtc);
        Assert.Equal(1, Assert.Single(_world.Fees.Charges.RemovedPayments).BankTransactionId);
        Assert.Equal(
            ReceiptStatus.Cancelled,
            Assert.Single(_world.Fees.Receipts.Receipts, r => r.FeeChargeId == charge.Id).Status);
        Assert.Empty(_world.Fees.Members.PayerAliases);
    }

    [Fact]
    public async Task Undo_KeepsTheAliasIfAnotherMatchedMovementStillUsesIt()
    {
        var member = Member(5, "Marta", "Puig Inventat");
        var first = _world.Fees.Charge(member.Id, amount: 20m);
        var second = _world.Fees.Charge(member.Id, amount: 20m);
        _world.Movements.AddTransaction(1, 20m, movement: "JOAN VILA INVENTAT", details: "QUOTA");
        _world.Movements.AddTransaction(2, 20m, movement: "JOAN VILA INVENTAT", details: "QUOTA");
        var service = _world.Reconciliation();
        await service.ConfirmAsync(1, member.Id, [first.Id], true, 9);
        await service.ConfirmAsync(2, member.Id, [second.Id], true, 9);

        await service.UndoAsync(1);

        Assert.Single(_world.Fees.Members.PayerAliases);
    }

    [Fact]
    public async Task Undo_CategorizedMovement_IsRejected_AndUnknownIsNotFound()
    {
        var transaction = _world.Movements.AddTransaction(1, -20m, BankTransactionStatus.Categorized);
        transaction.CategoryId = 4;
        var service = _world.Reconciliation();

        await AssertCode(ReconciliationErrorCode.AlreadyCategorized, () => service.UndoAsync(1));
        await AssertCode(ReconciliationErrorCode.TransactionNotFound, () => service.UndoAsync(99));
        Assert.Equal(BankTransactionStatus.Categorized, transaction.Status);
    }

    [Fact]
    public async Task Undo_NotAFee_GoesBackToUnreviewed()
    {
        var transaction = _world.Movements.AddTransaction(1, 20m, BankTransactionStatus.NotAFee);
        transaction.ReviewedByMemberId = 9;

        await _world.Reconciliation().UndoAsync(1);

        Assert.Equal(BankTransactionStatus.Unreviewed, transaction.Status);
        Assert.Null(transaction.ReviewedByMemberId);
    }

    [Fact]
    public void RemoveBankPayment_OnlyRemovesPaymentsFromTheBank()
    {
        var charge = new FeeCharge { Id = 1, Amount = 40m };
        charge.Payments.Add(new FeePayment { Id = 1, Amount = 20m, BankTransactionId = 7 });
        charge.Payments.Add(new FeePayment { Id = 2, Amount = 20m, Method = PaymentMethod.Cash });

        Assert.Equal(1, charge.RemoveBankPayment(1)!.Id);
        Assert.Null(charge.RemoveBankPayment(1));
        Assert.Throws<InvalidOperationException>(() => charge.RemoveBankPayment(2));
        Assert.Equal(2, Assert.Single(charge.Payments).Id);
    }

    private Member Member(int id, string firstName = "Persona", string? lastName = null)
    {
        var member = _world.Fees.Members.AddMember(id);
        member.FirstName = firstName;
        member.LastName = lastName ?? $"Inventada {id}";
        return member;
    }

    private static async Task AssertCode(ReconciliationErrorCode expected, Func<Task> action)
    {
        var error = await Assert.ThrowsAsync<ReconciliationException>(action);
        Assert.Equal(expected, error.Code);
    }
}
