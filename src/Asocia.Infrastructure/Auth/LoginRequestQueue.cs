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

    public bool TryEnqueue(string normalizedEmail) => _channel.Writer.TryWrite(normalizedEmail);

    public ChannelReader<string> Reader => _channel.Reader;
}
