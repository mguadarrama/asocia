using Asocia.Core.Fees;

namespace Asocia.Tests.Fees.UseCases;

// FeeChargeService de Core con repositorios falsos. Los tests con SQLite
// (FeeChargeServiceTests, FeeChargeCommandTests…) prueban el guardado, las
// consultas del adaptador y la transacción real.
public sealed class FeeChargeUseCaseTests
{
    private readonly FeesWorld _world = new();

    [Fact]
    public async Task Generate_CreatesForActiveRealMembersAndSkipsExisting()
    {
        _world.FeeTypes.AddType(1, FeeKind.Periodic, FeePeriod.Annual);
        _world.Members.AddMember(1);
        _world.Members.AddMember(2, systemAccount: true);
        _world.Members.AddMember(3, active: false);
        _world.Members.AddMember(4);
        _world.Members.AddMember(5, joinedOn: new DateOnly(2027, 6, 1));
        var period = new DateOnly(2027, 1, 1);
        _world.Charge(4, feeTypeId: 1, periodStart: period);

        var result = await _world.FeeChargeService().GenerateForPeriodAsync(
            1, period, new DateOnly(2027, 12, 31), new DateOnly(2027, 3, 31), 60m, " Quota 2027 ");

        Assert.Equal(new FeeChargeGenerationResult(1, 1), result);
        var created = Assert.Single(_world.Charges.Charges, c => c.MemberId == 1);
        Assert.Equal("Quota 2027", created.Concept);
        Assert.NotEqual(0, created.Id);
        Assert.Equal(1, _world.UnitOfWork.TransactionsCommitted);
        Assert.Equal(1, _world.UnitOfWork.SavesInsideTransaction);
    }

    [Theory]
    [InlineData(FeeKind.Entry, FeeRuleCode.FeeTypeMustBePeriodic)]
    [InlineData(FeeKind.Extraordinary, FeeRuleCode.FeeTypeMustBePeriodic)]
    public async Task Generate_NonPeriodicType_IsRejected(FeeKind kind, FeeRuleCode code)
    {
        _world.FeeTypes.AddType(1, kind, FeePeriod.None);

        var error = await Assert.ThrowsAsync<FeeValidationException>(() => _world.FeeChargeService()
            .GenerateForPeriodAsync(1, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31), new DateOnly(2027, 3, 31), 60m, "Quota"));

        Assert.Equal(code, Assert.Single(error.Violations).Code);
        Assert.Equal(0, _world.UnitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task Generate_UnknownTypeOrPeriodEndBeforeStart_IsRejected()
    {
        var unknown = await Assert.ThrowsAsync<FeeValidationException>(() => _world.FeeChargeService()
            .GenerateForPeriodAsync(9, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31), new DateOnly(2027, 3, 31), 60m, "Quota"));
        var backwards = await Assert.ThrowsAsync<FeeValidationException>(() => _world.FeeChargeService()
            .GenerateForPeriodAsync(9, new DateOnly(2027, 2, 1), new DateOnly(2027, 1, 31), new DateOnly(2027, 3, 31), 60m, "Quota"));

        Assert.Equal(FeeRuleCode.FeeTypeNotFound, Assert.Single(unknown.Violations).Code);
        Assert.Equal(FeeRuleCode.PeriodEndBeforeStart, Assert.Single(backwards.Violations).Code);
    }

    [Fact]
    public async Task Create_SystemAccountOrUnknownMember_IsRejected()
    {
        _world.FeeTypes.AddType(1, FeeKind.Extraordinary, FeePeriod.None);
        _world.Members.AddMember(2, systemAccount: true);

        var system = await Assert.ThrowsAsync<FeeValidationException>(() => _world.FeeChargeService()
            .CreateAsync(new FeeChargeCreateCommand(2, 1, 30m, new DateOnly(2027, 5, 1), "Derrama")));
        var unknown = await Assert.ThrowsAsync<FeeValidationException>(() => _world.FeeChargeService()
            .CreateAsync(new FeeChargeCreateCommand(9, 1, 30m, new DateOnly(2027, 5, 1), "Derrama")));

        Assert.Equal(FeeRuleCode.MemberSystemAccount, Assert.Single(system.Violations).Code);
        Assert.Equal(FeeRuleCode.MemberNotFound, Assert.Single(unknown.Violations).Code);
        Assert.Empty(_world.Charges.Charges);
    }

    [Fact]
    public async Task Create_UnknownTypeOrEmptyConcept_IsRejected()
    {
        _world.FeeTypes.AddType(1, FeeKind.Entry, FeePeriod.None);
        _world.Members.AddMember(1);

        var unknownType = await Assert.ThrowsAsync<FeeValidationException>(() => _world.FeeChargeService()
            .CreateAsync(new FeeChargeCreateCommand(1, 9, 30m, new DateOnly(2027, 5, 1), "Quota d'entrada")));
        var noConcept = await Assert.ThrowsAsync<FeeValidationException>(() => _world.FeeChargeService()
            .CreateAsync(new FeeChargeCreateCommand(1, 1, 30m, new DateOnly(2027, 5, 1), "  ")));

        Assert.Equal(FeeRuleCode.FeeTypeNotFound, Assert.Single(unknownType.Violations).Code);
        Assert.Equal(FeeRuleCode.ConceptRequired, noConcept.Code);
        Assert.Empty(_world.Charges.Charges);
    }

    [Fact]
    public async Task Create_PeriodicType_RejectedByCommandButAllowedBySingle()
    {
        _world.FeeTypes.AddType(1, FeeKind.Periodic, FeePeriod.Annual);
        _world.Members.AddMember(1);

        var error = await Assert.ThrowsAsync<FeeValidationException>(() => _world.FeeChargeService()
            .CreateAsync(new FeeChargeCreateCommand(1, 1, 30m, new DateOnly(2027, 5, 1), "Quota")));
        var charge = await _world.FeeChargeService()
            .CreateSingleAsync(1, 1, 30m, new DateOnly(2027, 5, 1), "Quota");

        Assert.Equal(FeeRuleCode.FeeTypeMustNotBePeriodic, Assert.Single(error.Violations).Code);
        Assert.Equal(nameof(FeeChargeCreateCommand.FeeTypeId), error.Violations[0].Field);
        Assert.NotEqual(0, charge.Id);
        Assert.Null(charge.PeriodStart);
        Assert.Equal(_world.Time.GetUtcNow().UtcDateTime, charge.CreatedAtUtc);
    }

    [Fact]
    public async Task RecordPayment_CompletingTheCharge_EmitsReceiptInsideTheSameTransaction()
    {
        _world.Members.AddMember(1);
        var charge = _world.Charge(1, amount: 20m, payments: [5m]);

        var payment = await _world.FeeChargeService().RecordPaymentAsync(
            charge.Id, 15m, new DateOnly(2027, 3, 20), PaymentMethod.Cash, notes: "  en mà ");

        Assert.NotEqual(0, payment.Id);
        Assert.Equal(charge.Id, payment.FeeChargeId);
        Assert.Equal("en mà", payment.Notes);
        var receipt = Assert.Single(_world.Receipts.Receipts);
        Assert.Equal("2027-0001", receipt.Number);
        Assert.Equal(ReceiptStatus.Issued, receipt.Status);
        Assert.Equal(PaymentMethod.Cash, receipt.PaymentMethod);
        Assert.Equal([true], _world.Receipts.SequenceReadsInTransaction);
        Assert.Equal(1, _world.UnitOfWork.TransactionsBegun);
        Assert.Equal(1, _world.UnitOfWork.TransactionsCommitted);
        Assert.Equal(_world.UnitOfWork.SaveCount, _world.UnitOfWork.SavesInsideTransaction);
    }

    [Fact]
    public async Task RecordPayment_Partial_DoesNotEmitReceipt()
    {
        _world.Members.AddMember(1);
        var charge = _world.Charge(1, amount: 20m);

        await _world.FeeChargeService().RecordPaymentAsync(charge.Id, 5m, new DateOnly(2027, 3, 20), PaymentMethod.Cash);

        Assert.Single(charge.Payments);
        Assert.Empty(_world.Receipts.Receipts);
    }

    [Fact]
    public async Task RecordPayment_Overpayment_IsRejectedUnlessAllowed()
    {
        _world.Members.AddMember(1);
        var charge = _world.Charge(1, amount: 20m, payments: [15m]);

        var error = await Assert.ThrowsAsync<FeeOverpaymentException>(() => _world.FeeChargeService()
            .RecordPaymentAsync(charge.Id, 10m, new DateOnly(2027, 3, 20), PaymentMethod.Cash));
        Assert.Equal(10m, error.Attempted);
        Assert.Equal(5m, error.Pending);
        Assert.Single(charge.Payments);

        await _world.FeeChargeService().RecordPaymentAsync(
            charge.Id, 10m, new DateOnly(2027, 3, 20), PaymentMethod.Cash, allowOverpayment: true);
        Assert.Equal(2, charge.Payments.Count);
    }

    [Fact]
    public async Task RecordPayment_CancelledOrUnknownOrBadAmount_IsRejected()
    {
        var charge = _world.Charge(1);
        charge.CancelledAtUtc = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var service = _world.FeeChargeService();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RecordPaymentAsync(charge.Id, 5m, new DateOnly(2027, 3, 20), PaymentMethod.Cash));
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.RecordPaymentAsync(999, 5m, new DateOnly(2027, 3, 20), PaymentMethod.Cash));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.RecordPaymentAsync(charge.Id, 5.001m, new DateOnly(2027, 3, 20), PaymentMethod.Cash));
        Assert.Empty(charge.Payments);
    }

    [Fact]
    public async Task RecordPayment_CommandWithTooLongNotes_IsRejected()
    {
        _world.Members.AddMember(1);
        var charge = _world.Charge(1, amount: 20m);

        var error = await Assert.ThrowsAsync<FeeValidationException>(() => _world.FeeChargeService()
            .RecordPaymentAsync(new FeePaymentCommand(
                charge.Id, 5m, new DateOnly(2027, 3, 20), PaymentMethod.Cash, Notes: new string('x', 501))));

        Assert.Equal(FeeRuleCode.NotesTooLong, error.Code);
        Assert.Empty(charge.Payments);
    }

    [Fact]
    public async Task RecordPayment_InsideCallerTransaction_UsesPassThroughAndLeavesCommitToCaller()
    {
        var charge = _world.Charge(1, amount: 20m);

        await using (var outer = await _world.UnitOfWork.BeginTransactionAsync())
        {
            await _world.FeeChargeService().RecordPaymentAsync(
                charge.Id, 5m, new DateOnly(2027, 3, 20), PaymentMethod.BankTransfer, bankTransactionId: 77);

            Assert.Equal(1, _world.UnitOfWork.TransactionsBegun);
            Assert.Equal(1, _world.UnitOfWork.NestedTransactionsBegun);
            Assert.Equal(0, _world.UnitOfWork.TransactionsCommitted);
            Assert.True(_world.UnitOfWork.InTransaction);
        }

        Assert.Equal(77, Assert.Single(charge.Payments).BankTransactionId);
    }

    [Fact]
    public async Task RemovePayment_FromBankOrCash_IsRejected()
    {
        var charge = _world.Charge(1, amount: 20m, payments: [5m, 5m]);
        var bank = charge.Payments.First();
        bank.BankTransactionId = 42;
        var cash = charge.Payments.Last();
        _world.Charges.CashLinkedPayments.Add(cash.Id);
        var service = _world.FeeChargeService();

        var bankError = await Assert.ThrowsAsync<BankPaymentRemovalException>(() => service.RemovePaymentAsync(bank.Id));
        var cashError = await Assert.ThrowsAsync<CashPaymentRemovalException>(() => service.RemovePaymentAsync(cash.Id));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.RemovePaymentAsync(12345));

        Assert.Equal(42, bankError.BankTransactionId);
        Assert.Equal(cash.Id, cashError.PaymentId);
        Assert.Equal(2, charge.Payments.Count);
        Assert.Empty(_world.Charges.RemovedPayments);
    }

    [Fact]
    public async Task RemovePayment_ChargeNoLongerPaid_AnnulsItsReceipt()
    {
        _world.Members.AddMember(1);
        var charge = _world.Charge(1, amount: 20m);
        var service = _world.FeeChargeService();
        var payment = await service.RecordPaymentAsync(charge.Id, 20m, new DateOnly(2027, 3, 20), PaymentMethod.Cash);
        var receipt = Assert.Single(_world.Receipts.Receipts);

        await service.RemovePaymentAsync(payment.Id);

        Assert.Empty(charge.Payments);
        Assert.Same(payment, Assert.Single(_world.Charges.RemovedPayments));
        Assert.Equal(ReceiptStatus.Cancelled, receipt.Status);
        Assert.Equal(ReceiptCancelReasons.PaymentRemoved, receipt.CancelReason);
        Assert.False(receipt.IsManualCancellation);
    }

    [Fact]
    public async Task Cancel_AppliesRulesAndKeepsTheCleanReason()
    {
        var paid = _world.Charge(1, payments: [5m]);
        var free = _world.Charge(1);
        var service = _world.FeeChargeService();

        var hasPayments = await Assert.ThrowsAsync<FeeValidationException>(
            () => service.CancelAsync(paid.Id, "Error"));
        var noReason = await Assert.ThrowsAsync<FeeValidationException>(
            () => service.CancelAsync(free.Id, "   "));
        await service.CancelAsync(new FeeChargeCancelCommand(free.Id, "  Duplicada "));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CancelAsync(free.Id, "Altra vegada"));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.CancelAsync(999, "Error"));

        Assert.Equal(FeeRuleCode.ChargeHasPayments, Assert.Single(hasPayments.Violations).Code);
        Assert.Equal(FeeRuleCode.ReasonRequired, Assert.Single(noReason.Violations).Code);
        Assert.Null(paid.CancelledAtUtc);
        Assert.Equal("Duplicada", free.CancelReason);
        Assert.Equal(_world.Time.GetUtcNow().UtcDateTime, free.CancelledAtUtc);
    }
}
