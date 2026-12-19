using Asocia.Core.Email;

namespace Asocia.Tests.Email.UseCases;

// Adaptadores falsos en memoria de la cola de emails.
internal sealed class FakeEmailOutboxRepository : IEmailOutboxRepository
{
    private int _nextId = 1;

    public List<OutboxMessage> Messages { get; } = [];

    public Dictionary<string, int> MemberIdsByAddress { get; } = new(StringComparer.Ordinal);

    // Se ejecuta en cada ListDueAsync, antes de responder: simula que otra
    // petición encola algo a mitad de la pasada.
    public Action<FakeEmailOutboxRepository>? BeforeListDue { get; set; }

    public Task<int?> FindMemberIdByAddressAsync(string normalizedAddress, CancellationToken ct = default) =>
        Task.FromResult(MemberIdsByAddress.TryGetValue(normalizedAddress, out var id) ? id : (int?)null);

    public Task<IReadOnlyList<OutboxMessage>> ListDueAsync(DateTime nowUtc, int take, CancellationToken ct = default)
    {
        BeforeListDue?.Invoke(this);
        return Task.FromResult<IReadOnlyList<OutboxMessage>>(Messages
            .Where(m => m.Status == OutboxStatus.Pending && m.NotBeforeUtc <= nowUtc)
            .OrderBy(m => m.Priority)
            .ThenBy(m => m.CreatedAtUtc)
            .ThenBy(m => m.Id)
            .Take(take)
            .ToList());
    }

    public Task<int> CountSentBetweenAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) =>
        Task.FromResult(Messages.Count(
            m => m.Status == OutboxStatus.Sent && m.SentAtUtc >= fromUtc && m.SentAtUtc < toUtc));

    public Task<int> CountByStatusAsync(OutboxStatus status, CancellationToken ct = default) =>
        Task.FromResult(Messages.Count(m => m.Status == status));

    public Task<IReadOnlyList<OutboxMessage>> ListFailedAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<OutboxMessage>>(Messages.Where(m => m.Status == OutboxStatus.Failed).ToList());

    public void Add(OutboxMessage message)
    {
        message.Id = _nextId++;
        Messages.Add(message);
    }
}

internal sealed class FakeOutboxQueries(FakeEmailOutboxRepository outbox) : IOutboxQueryService
{
    public int? LastTake { get; private set; }

    public Task<IReadOnlyList<FailedOutboxMessage>> ListFailedAsync(int take, CancellationToken ct = default)
    {
        LastTake = take;
        return Task.FromResult<IReadOnlyList<FailedOutboxMessage>>(outbox.Messages
            .Where(m => m.Status == OutboxStatus.Failed)
            .OrderByDescending(m => m.CreatedAtUtc)
            .Take(take)
            .Select(m => new FailedOutboxMessage(m.Id, m.ToAddress, m.Subject, m.Attempts, m.LastError, m.CreatedAtUtc))
            .ToList());
    }
}

internal sealed class FakeEmailOutboxSettings : IEmailOutboxSettings
{
    public bool IsConfigured { get; set; } = true;

    public int DailyLimit { get; set; }

    public int MaxAttempts { get; set; } = 5;
}

// «Cifra» con un prefijo; lo que no lo lleva no se puede descifrar.
internal sealed class FakeBodyProtector : IEmailBodyProtector
{
    public const string Prefix = "cifrado:";

    public string Protect(string plainText) => Prefix + plainText;

    public bool TryUnprotect(string protectedText, out string plainText)
    {
        if (protectedText.StartsWith(Prefix, StringComparison.Ordinal))
        {
            plainText = protectedText[Prefix.Length..];
            return true;
        }

        plainText = "";
        return false;
    }
}

internal sealed class FakeOutboxNotifier : IOutboxNotifier
{
    public int Notifications { get; private set; }

    public void Notify() => Notifications++;
}

internal sealed class FakeErrorClassifier : IEmailSendErrorClassifier
{
    public string Classify(Exception exception) =>
        exception is TimeoutException ? OutboxErrorCodes.Timeout : OutboxErrorCodes.Unknown;
}

internal sealed class FakeOutboxMonitor : IEmailOutboxMonitor
{
    public List<string> Events { get; } = [];

    public void DailyLimitReached(int dailyLimit) => Events.Add($"limit:{dailyLimit}");

    public void BodyUnreadable(int outboxId) => Events.Add($"unreadable:{outboxId}");

    public void GaveUp(int outboxId, int attempts, string errorCode) =>
        Events.Add($"failed:{outboxId}:{attempts}:{errorCode}");

    public void WillRetry(int outboxId, int attempts, string errorCode, DateTime notBeforeUtc) =>
        Events.Add($"retry:{outboxId}:{attempts}:{errorCode}");
}

// Transporte que guarda lo enviado y puede fallar con una excepción dada.
internal sealed class RecordingTransport : IEmailTransport
{
    public List<EmailMessage> Sent { get; } = [];

    public Exception? Failure { get; set; }

    public Action? OnSend { get; set; }

    public Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        OnSend?.Invoke();
        if (Failure is { } failure)
        {
            throw failure;
        }

        Sent.Add(message);
        return Task.CompletedTask;
    }
}
