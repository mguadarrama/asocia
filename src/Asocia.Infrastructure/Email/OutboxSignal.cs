using Asocia.Core.Email;

namespace Asocia.Infrastructure.Email;

// Senal para despertar al OutboxDispatcher cuando se encola un email,
// sin esperar al siguiente PollSeconds. El semaforo solo guarda una
// senal pendiente: muchas encolas seguidas despiertan una sola pasada,
// que ya procesa todo lo pendiente.
public sealed class OutboxSignal : IOutboxNotifier
{
    private readonly SemaphoreSlim _semaphore = new(0, 1);

    public void Notify()
    {
        if (_semaphore.CurrentCount == 0)
        {
            try
            {
                _semaphore.Release();
            }
            catch (SemaphoreFullException)
            {
                // Otro hilo ya aviso: no pasa nada.
            }
        }
    }

    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken ct) =>
        _semaphore.WaitAsync(timeout, ct);
}
