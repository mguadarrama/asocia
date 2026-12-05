namespace Asocia.Infrastructure.Ledger;

// Foto del estado del buzon. Enabled viene de la configuracion; lo demas lo
// actualiza cada vuelta el procesador. Vive en memoria: al reiniciar la app
// el estado vuelve a "funcionando" sin hora hasta la primera lectura.
public sealed record InboxStatus(
    bool Enabled,
    string State,
    DateTime? LastReadAtUtc,
    string? LastErrorCode,
    DateTime? LastErrorAtUtc);

// Estado compartido entre el servicio en segundo plano y el endpoint de
// Ajustes. Es singleton y se actualiza desde una sola vuelta a la vez.
public sealed class InboxStatusStore
{
    private readonly object _gate = new();
    private DateTime? _lastReadAtUtc;
    private string? _lastErrorCode;
    private DateTime? _lastErrorAtUtc;

    public void MarkRead(DateTime atUtc)
    {
        lock (_gate)
        {
            _lastReadAtUtc = atUtc;
        }
    }

    public void MarkError(string errorCode, DateTime atUtc)
    {
        lock (_gate)
        {
            _lastErrorCode = errorCode;
            _lastErrorAtUtc = atUtc;
        }
    }

    public InboxStatus Snapshot(bool enabled)
    {
        lock (_gate)
        {
            var state = !enabled
                ? "Disabled"
                : _lastErrorAtUtc is not null
                    && (_lastReadAtUtc is null || _lastErrorAtUtc > _lastReadAtUtc)
                        ? "Error"
                        : "Working";

            return new InboxStatus(
                enabled, state, _lastReadAtUtc, _lastErrorCode, _lastErrorAtUtc);
        }
    }
}
