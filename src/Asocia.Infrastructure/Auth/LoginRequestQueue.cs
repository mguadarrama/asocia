using System.Threading.Channels;

namespace Asocia.Infrastructure.Auth;

// Cola de peticiones de enlace magico: el POST de login mete el email
// normalizado y responde inmediatamente; un unico consumidor en segundo
// plano las procesa en serie, asi el recuento de tokens por email queda
// serializado. Acotada y con DropWrite: llena, se descarta la peticion
// (la pagina ya ha respondido igual).
public sealed class LoginRequestQueue
{
    public const int Capacity = 1000;

    private readonly Channel<string> _channel = Channel.CreateBounded<string>(
        new BoundedChannelOptions(Capacity)
        {
            SingleWriter = false,
            SingleReader = true,
            FullMode = BoundedChannelFullMode.DropWrite,
        });

    private int _inflight;

    // Peticiones encoladas pendientes de procesar (incluida la que el
    // consumidor tiene entre manos). Los tests esperan a que llegue a 0.
    public int InFlight => Volatile.Read(ref _inflight);

    public bool TryEnqueue(string normalizedEmail)
    {
        if (!_channel.Writer.TryWrite(normalizedEmail))
        {
            return false;
        }

        Interlocked.Increment(ref _inflight);
        return true;
    }

    public ChannelReader<string> Reader => _channel.Reader;

    public void CompleteItem() => Interlocked.Decrement(ref _inflight);
}
