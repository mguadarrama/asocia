using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Asocia.Web.Api.Public;

// Limite por IP de "/public/contact/reveal": 10 peticiones cada 10
// minutos. Es una politica propia (no la del enlace magico) para que el
// 429 lleve su codigo y para no compartir el contador con el login. Cuando
// se supera, la respuesta es 429 con "public.rate_limited".
public sealed class PublicContactRateLimitPolicy : IRateLimiterPolicy<string>
{
    public const string Name = "public-contact-reveal";

    private const int PermitLimit = 10;

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    public Func<OnRejectedContext, CancellationToken, ValueTask>? OnRejected =>
        static async (context, _) =>
        {
            await ApiProblems.WriteAsync(
                context.HttpContext,
                StatusCodes.Status429TooManyRequests,
                PublicErrorCodes.RateLimited);
        };

    public RateLimitPartition<string> GetPartition(HttpContext httpContext) =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = PermitLimit,
                Window = Window,
                QueueLimit = 0,
                AutoReplenishment = true,
            });
}
