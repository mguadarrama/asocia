using Asocia.Core.Email;
using Asocia.Web.Api.Settings;
using Asocia.Web.Auth;

namespace Asocia.Web.Api.Email;

// Estado de la cola (Ajustes → Emails) y reintento de los fallidos. Mismos
// permisos que la pagina: solo el administrador.
public static class EmailOutboxEndpoints
{
    public static RouteGroupBuilder MapEmailOutboxApi(this RouteGroupBuilder api)
    {
        // La cola es Ajustes → Emails: sus codigos son settings.*.
        api.WithApiExceptionTranslator<SettingsExceptionTranslator>();

        api.MapGet("/email/outbox", GetAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("EmailOutboxGet")
            .WithTags("Email")
            .Produces<OutboxResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapPost("/email/outbox/retry", RetryAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("EmailOutboxRetry")
            .WithTags("Email")
            .Produces<OutboxRetryResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return api;
    }

    private static async Task<IResult> GetAsync(
        IOutboxService outbox,
        CancellationToken ct)
    {
        var stats = await outbox.GetStatsAsync(ct);
        var failed = await outbox.ListFailedAsync(ct: ct);

        return Results.Ok(
            new OutboxResponse(
                new OutboxStatsResponse(
                    stats.Pending,
                    stats.SentToday,
                    stats.Failed,
                    stats.DailyLimit),
                failed
                    .Select(message => new OutboxFailedResponse(
                        message.Id,
                        message.ToAddress,
                        message.Subject,
                        message.Attempts,
                        message.LastError,
                        message.CreatedAtUtc))
                    .ToList()));
    }

    private static async Task<IResult> RetryAsync(
        IOutboxService outbox,
        CancellationToken ct)
    {
        var retried = await outbox.RetryFailedAsync(ct);
        return Results.Ok(new OutboxRetryResponse(retried));
    }
}
