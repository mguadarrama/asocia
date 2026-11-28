using Asocia.Core.Banking;
using Asocia.Core.Email;
using Asocia.Core.Fees;
using Asocia.Core.Members;

namespace Asocia.Tests.Support;

// Constructores de datos inventados para los tests.
// Nombres y emails ficticios (@example.org), IBAN de ejemplo.
public static class TestData
{
    private static int _memberNumber = 1000;
    private static int _emailSeq;

    public static Member Member(
        string firstName = "Marta",
        string lastName = "Puig Soler",
        string? email = null,
        DateOnly? joinedOn = null,
        TimeProvider? time = null)
    {
        var now = (time ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        return new Member
        {
            MemberNumber = Interlocked.Increment(ref _memberNumber),
            FirstName = firstName,
            LastName = lastName,
            Email = email ?? $"socia{Interlocked.Increment(ref _emailSeq)}@example.org",
            JoinedOn = joinedOn ?? new DateOnly(2027, 1, 10),
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
    }

    public static MemberRole Role(int memberId, AppRole role) =>
        new() { MemberId = memberId, Role = role };

    public static FeeType FeeType(
        string name = "Cuota anual",
        FeeKind kind = FeeKind.Periodic,
        FeePeriod period = FeePeriod.Annual,
        decimal defaultAmount = 60,
        bool isActive = true) =>
        new()
        {
            Name = name,
            Kind = kind,
            Period = period,
            DefaultAmount = defaultAmount,
            IsActive = isActive,
        };

    public static FeeCharge FeeCharge(
        int memberId,
        int feeTypeId,
        decimal amount = 60,
        DateOnly? periodStart = null,
        DateOnly? dueDate = null,
        TimeProvider? time = null) =>
        new()
        {
            MemberId = memberId,
            FeeTypeId = feeTypeId,
            Concept = "Cuota anual 2027",
            PeriodStart = periodStart ?? new DateOnly(2027, 1, 1),
            PeriodEnd = new DateOnly(2027, 12, 31),
            Amount = amount,
            DueDate = dueDate ?? new DateOnly(2027, 3, 31),
            CreatedAtUtc = (time ?? TimeProvider.System).GetUtcNow().UtcDateTime,
        };

    public static FeePayment FeePayment(
        int feeChargeId,
        decimal amount,
        DateOnly? paidOn = null,
        TimeProvider? time = null) =>
        new()
        {
            FeeChargeId = feeChargeId,
            Amount = amount,
            PaidOn = paidOn ?? new DateOnly(2027, 2, 15),
            Method = PaymentMethod.BankTransfer,
            RecordedAtUtc = (time ?? TimeProvider.System).GetUtcNow().UtcDateTime,
        };

    public static BankAccount BankAccount(
        string displayName = "Cuenta principal",
        string iban = "ES0000000000000000000000",
        string parserKey = "caixabank",
        TimeProvider? time = null) =>
        new()
        {
            DisplayName = displayName,
            Iban = iban,
            ParserKey = parserKey,
            CreatedAtUtc = (time ?? TimeProvider.System).GetUtcNow().UtcDateTime,
        };

    public static OutboxMessage Outbox(EmailPriority priority, TimeProvider? time = null)
    {
        var now = (time ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        return new OutboxMessage
        {
            ToAddress = "socia@example.org",
            Subject = "Asunto de prueba",
            HtmlBody = "<p>Hola</p>",
            TextBody = "Hola",
            Priority = priority,
            Status = OutboxStatus.Pending,
            NotBeforeUtc = now,
            CreatedAtUtc = now,
            Category = "notice",
        };
    }
}
