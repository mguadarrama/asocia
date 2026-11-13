using Asocia.Core.Email;

namespace Asocia.Tests.Support;

// Transporte falso que guarda los emails en memoria para los tests.
public sealed class FakeEmailTransport : IEmailTransport
{
    private readonly Lock _lock = new();
    private readonly List<EmailMessage> _sent = [];

    public IReadOnlyList<EmailMessage> Sent
    {
        get
        {
            lock (_lock)
            {
                return _sent.ToList();
            }
        }
    }

    public Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        lock (_lock)
        {
            _sent.Add(message);
        }

        return Task.CompletedTask;
    }
}
