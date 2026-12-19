using Asocia.Core.Common;
using Asocia.Core.Fees;
using Asocia.Tests.Settings.UseCases;

namespace Asocia.Tests.Fees.UseCases;

// Adaptadores falsos en memoria para probar los casos de uso de Fees sin
// SQLite. Imitan lo que importa de EF: las filas nuevas reciben su id al
// guardar (FakeUnitOfWork.Saving) y los índices únicos se comprueban en
// ese momento, con UniqueConstraintException como EfUnitOfWork.
internal sealed class FakeFeeChargeRepository : IFeeChargeRepository
{
    private int _nextChargeId = 500;
    private int _nextPaymentId = 9000;

    public FakeFeeChargeRepository(FakeUnitOfWork unitOfWork)
    {
        UnitOfWork = unitOfWork;
        unitOfWork.Saving += OnSaving;
    }

    public FakeUnitOfWork UnitOfWork { get; }

    public List<FeeCharge> Charges { get; } = [];

    public List<FeePayment> RemovedPayments { get; } = [];

    public HashSet<int> CashLinkedPayments { get; } = [];

    // Se ejecuta una vez en el siguiente guardado, antes de comprobar los
    // índices: simula otra petición que guarda lo mismo a la vez.
    public Action? BeforeNextSave { get; set; }

    public int DiscardCalls { get; private set; }

    public FeeCharge AddSaved(FeeCharge charge)
    {
        if (charge.Id == 0)
        {
            charge.Id = _nextChargeId++;
        }

        foreach (var payment in charge.Payments)
        {
            payment.FeeChargeId = charge.Id;
            if (payment.Id == 0)
            {
                payment.Id = _nextPaymentId++;
            }
        }

        Charges.Add(charge);
        return charge;
    }

    public Task<FeeCharge?> FindAsync(int chargeId, CancellationToken ct = default) =>
        Task.FromResult(Charges.FirstOrDefault(c => c.Id == chargeId && c.Id != 0));

    public Task<FeeCharge?> FindWithMemberAsync(int chargeId, CancellationToken ct = default) =>
        FindAsync(chargeId, ct);

    public int ListByIdsCalls { get; private set; }

    public Task<IReadOnlyList<FeeCharge>> ListByIdsAsync(
        IReadOnlyCollection<int> chargeIds, CancellationToken ct = default)
    {
        ListByIdsCalls++;
        return Task.FromResult<IReadOnlyList<FeeCharge>>(Charges
            .Where(c => c.Id != 0 && chargeIds.Contains(c.Id))
            .ToList());
    }

    public Task<IReadOnlyList<FeeCharge>> ListByBankTransactionAsync(
        int bankTransactionId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<FeeCharge>>(Charges
            .Where(c => c.Payments.Any(p => p.BankTransactionId == bankTransactionId))
            .OrderBy(c => c.Id)
            .ToList());

    public Task<FeeCharge?> FindByPaymentAsync(int paymentId, CancellationToken ct = default) =>
        Task.FromResult(Charges.FirstOrDefault(c => c.Payments.Any(p => p.Id == paymentId)));

    public Task<IReadOnlyList<FeeCharge>> ListWithMemberAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<FeeCharge>>(Charges.ToList());

    public Task<bool> IsPaymentLinkedToCashEntryAsync(int paymentId, CancellationToken ct = default) =>
        Task.FromResult(CashLinkedPayments.Contains(paymentId));

    public Task<IReadOnlySet<int>> ListMemberIdsWithChargeAsync(
        int feeTypeId, DateOnly periodStart, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<int>>(Charges
            .Where(c => c.FeeTypeId == feeTypeId && c.PeriodStart == periodStart)
            .Select(c => c.MemberId)
            .ToHashSet());

    public Task<bool> AnyForFeeTypeAsync(int feeTypeId, CancellationToken ct = default) =>
        Task.FromResult(Charges.Any(c => c.FeeTypeId == feeTypeId));

    public Task<IReadOnlyList<FeeCharge>> ListRecurringAsync(int memberId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<FeeCharge>>(Charges
            .Where(c => c.MemberId == memberId && c.IsRecurring && c.PeriodStart != null)
            .ToList());

    public Task<IReadOnlyList<FeeCharge>> ListRecurringBetweenAsync(
        int memberId, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<FeeCharge>>(Charges
            .Where(c => c.MemberId == memberId && c.IsRecurring
                && c.PeriodStart >= from && c.PeriodStart <= to)
            .ToList());

    public Task<IReadOnlyList<FeeCharge>> ListActiveRecurringAsync(int memberId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<FeeCharge>>(Charges
            .Where(c => c.MemberId == memberId && c.IsRecurring
                && c.CancelledAtUtc == null && c.PeriodStart != null)
            .ToList());

    public Task<FeeCharge?> FindRecurringMonthAsync(int memberId, DateOnly month, CancellationToken ct = default) =>
        Task.FromResult(Charges.FirstOrDefault(
            c => c.MemberId == memberId && c.IsRecurring && c.PeriodStart == month));

    public void Add(FeeCharge charge) => Charges.Add(charge);

    public void RemovePayment(FeePayment payment) => RemovedPayments.Add(payment);

    public void DiscardPendingAdds()
    {
        DiscardCalls++;
        Charges.RemoveAll(c => c.Id == 0);
    }

    private void OnSaving()
    {
        if (BeforeNextSave is { } concurrent)
        {
            BeforeNextSave = null;
            concurrent();
        }

        // Índice único filtrado de las cuotas mensuales y el de tipo y
        // periodo, como en FeeChargeConfiguration.
        var monthly = Charges
            .Where(c => c.IsRecurring && c.PeriodStart != null && c.CancelledAtUtc == null)
            .GroupBy(c => (c.MemberId, c.PeriodStart))
            .Any(g => g.Count() > 1);
        var byType = Charges
            .Where(c => c.PeriodStart != null)
            .GroupBy(c => (c.MemberId, c.FeeTypeId, c.PeriodStart))
            .Any(g => g.Count() > 1);
        if (monthly || byType)
        {
            throw new UniqueConstraintException();
        }

        foreach (var charge in Charges.Where(c => c.Id == 0))
        {
            charge.Id = _nextChargeId++;
        }

        foreach (var charge in Charges)
        {
            foreach (var payment in charge.Payments.Where(p => p.Id == 0))
            {
                payment.Id = _nextPaymentId++;
                payment.FeeChargeId = charge.Id;
            }
        }
    }
}

internal sealed class FakeFeeTypeRepository : IFeeTypeRepository
{
    private int _nextId = 100;

    public List<FeeType> Types { get; } = [];

    public List<FeeType> Removed { get; } = [];

    public FeeType AddType(
        int id,
        FeeKind kind = FeeKind.Periodic,
        FeePeriod period = FeePeriod.Monthly,
        decimal amount = 20m,
        bool active = true,
        int dueDay = 10,
        int earlyPaymentDays = 5)
    {
        var feeType = new FeeType
        {
            Id = id,
            Name = $"Tipus inventat {id}",
            Kind = kind,
            Period = period,
            DefaultAmount = amount,
            IsActive = active,
            DueDay = dueDay,
            EarlyPaymentDays = earlyPaymentDays,
        };
        Types.Add(feeType);
        return feeType;
    }

    public Task<FeeType?> FindAsync(int feeTypeId, CancellationToken ct = default) =>
        Task.FromResult(Types.FirstOrDefault(t => t.Id == feeTypeId));

    public void Add(FeeType feeType)
    {
        if (feeType.Id == 0)
        {
            feeType.Id = _nextId++;
        }

        Types.Add(feeType);
    }

    public void Remove(FeeType feeType)
    {
        Types.Remove(feeType);
        Removed.Add(feeType);
    }
}

internal sealed class FakeReceiptRepository : IReceiptRepository
{
    private int _nextId = 700;

    public FakeReceiptRepository(FakeUnitOfWork unitOfWork)
    {
        unitOfWork.Saving += OnSaving;
    }

    public List<Receipt> Receipts { get; } = [];

    // Cuántas veces se leyó el siguiente número con una transacción
    // abierta (debe ser siempre así).
    public List<bool> SequenceReadsInTransaction { get; } = [];

    public FakeUnitOfWork? UnitOfWork { get; set; }

    public Task<Receipt?> FindAsync(int receiptId, CancellationToken ct = default) =>
        Task.FromResult(Receipts.FirstOrDefault(r => r.Id == receiptId && r.Id != 0));

    public Task<IReadOnlyList<Receipt>> ListByChargeAsync(int chargeId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Receipt>>(Receipts.Where(r => r.FeeChargeId == chargeId).ToList());

    public Task<IReadOnlyList<Receipt>> ListAllAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Receipt>>(Receipts.ToList());

    public Task<int> NextSequenceAsync(int year, CancellationToken ct = default)
    {
        SequenceReadsInTransaction.Add(UnitOfWork?.InTransaction ?? false);
        return Task.FromResult((Receipts.Where(r => r.Year == year).Select(r => (int?)r.Sequence).Max() ?? 0) + 1);
    }

    public void Add(Receipt receipt) => Receipts.Add(receipt);

    private void OnSaving()
    {
        // Índices únicos de ReceiptConfiguration.
        if (Receipts.GroupBy(r => r.Number).Any(g => g.Count() > 1)
            || Receipts.GroupBy(r => (r.Year, r.Sequence)).Any(g => g.Count() > 1)
            || Receipts.Where(r => r.Status == ReceiptStatus.Issued)
                .GroupBy(r => r.FeeChargeId).Any(g => g.Count() > 1))
        {
            throw new UniqueConstraintException();
        }

        foreach (var receipt in Receipts.Where(r => r.Id == 0))
        {
            receipt.Id = _nextId++;
        }
    }
}

internal sealed class FakeReceiptIssuerProvider : IReceiptIssuerProvider
{
    public string EntityName { get; set; } = "Associació Inventada";

    public string? TaxId { get; set; } = "G00000000";

    public string? DefaultCulture { get; set; } = "ca";

    // Fecha de emisión en la asociación. Sin valor, la fecha UTC.
    public DateOnly? IssuedOn { get; set; }

    public Task<ReceiptIssuer> GetAsync(DateTime issuedAtUtc, CancellationToken ct = default) =>
        Task.FromResult(new ReceiptIssuer(
            EntityName, TaxId, DefaultCulture, IssuedOn ?? DateOnly.FromDateTime(issuedAtUtc)));
}

internal sealed class FakeReceiptQueries : IReceiptQueryService
{
    public List<string> Calls { get; } = [];

    public Task<ReceiptInfo?> GetByChargeAsync(int chargeId, CancellationToken ct = default)
    {
        Calls.Add($"charge:{chargeId}");
        return Task.FromResult<ReceiptInfo?>(null);
    }

    public Task<ReceiptInfo?> GetByIdAsync(int receiptId, CancellationToken ct = default)
    {
        Calls.Add($"id:{receiptId}");
        return Task.FromResult<ReceiptInfo?>(null);
    }

    public Task<ReceiptDetails?> GetDetailsAsync(int receiptId, CancellationToken ct = default)
    {
        Calls.Add($"details:{receiptId}");
        return Task.FromResult<ReceiptDetails?>(null);
    }
}

internal sealed class FakeFeeTypeQueries : IFeeTypeQueryService
{
    public List<string> Calls { get; } = [];

    public Task<FeeTypeList> ListAsync(bool showAll, CancellationToken ct = default)
    {
        Calls.Add($"list:{showAll}");
        return Task.FromResult(new FeeTypeList([], 0));
    }

    public Task<FeeTypeValues?> GetAsync(int feeTypeId, CancellationToken ct = default)
    {
        Calls.Add($"get:{feeTypeId}");
        return Task.FromResult<FeeTypeValues?>(null);
    }
}

// Todos los fakes de un scope, montados como el contenedor: comparten el
// mismo FakeUnitOfWork, igual que los adaptadores EF comparten el contexto.
internal sealed class FeesWorld
{
    public FeesWorld()
    {
        Members = new Asocia.Tests.Members.UseCases.FakeMemberRepository(UnitOfWork);
        Charges = new FakeFeeChargeRepository(UnitOfWork);
        Receipts = new FakeReceiptRepository(UnitOfWork) { UnitOfWork = UnitOfWork };
        Clock.UnitOfWork = UnitOfWork;
    }

    public FakeUnitOfWork UnitOfWork { get; } = new();

    public Asocia.Tests.Members.UseCases.FakeMemberRepository Members { get; }

    public FakeFeeChargeRepository Charges { get; }

    public FakeFeeTypeRepository FeeTypes { get; } = new();

    public FakeReceiptRepository Receipts { get; }

    public FakeReceiptIssuerProvider Issuer { get; } = new();

    public FakeReceiptQueries ReceiptQueries { get; } = new();

    public FakeFeeTypeQueries FeeTypeQueries { get; } = new();

    public Asocia.Tests.Members.UseCases.FakeAssociationClock Clock { get; } = new(new DateOnly(2027, 4, 1));

    public Asocia.Tests.Support.FakeTimeProvider Time { get; } = new();

    public Asocia.Tests.Members.UseCases.FakeRecurringFeeService FakeRecurring { get; } = new();

    public ReceiptSynchronizer Synchronizer() =>
        new(Charges, Receipts, Issuer, UnitOfWork, Time);

    public FeeChargeService FeeChargeService() =>
        new(Charges, FeeTypes, Members, Synchronizer(), UnitOfWork, Time);

    public ReceiptService ReceiptService() =>
        new(Synchronizer(), Receipts, ReceiptQueries, UnitOfWork, Time);

    public RecurringFeeService RecurringFeeService() =>
        new(Charges, FeeTypes, Members, UnitOfWork, Time);

    public FeeTypeService FeeTypeService() =>
        new(FeeTypes, Charges, Members, FeeTypeQueries, UnitOfWork, Clock, FakeRecurring);

    // Deuda ya guardada, con pagos opcionales (también guardados).
    public FeeCharge Charge(
        int memberId,
        decimal amount = 20m,
        int feeTypeId = 1,
        DateOnly? periodStart = null,
        bool recurring = false,
        params decimal[] payments)
    {
        var charge = new FeeCharge
        {
            MemberId = memberId,
            FeeTypeId = feeTypeId,
            Concept = periodStart is { } p ? RecurringFeeCalendar.ToConcept(p) : "Quota inventada",
            PeriodStart = periodStart,
            PeriodEnd = periodStart?.AddMonths(1).AddDays(-1),
            Amount = amount,
            DueDate = periodStart?.AddDays(9) ?? new DateOnly(2027, 3, 31),
            IsRecurring = recurring,
            Member = Members.Members.FirstOrDefault(m => m.Id == memberId),
        };
        foreach (var paid in payments)
        {
            charge.Payments.Add(new FeePayment
            {
                Amount = paid,
                PaidOn = new DateOnly(2027, 3, 1),
                Method = PaymentMethod.BankTransfer,
            });
        }

        return Charges.AddSaved(charge);
    }
}
