using System.Net.Mail;
using Asocia.Infrastructure.Auth;
using Asocia.Web.Auth;
using Asocia.Web.Modules;
using Microsoft.AspNetCore.Antiforgery;

namespace Asocia.Web.Api.Auth;

// Endpoints de sesion de la API. Reutilizan exactamente las mismas reglas
// que las paginas Auth/Login y Auth/Verify: cola con limitador por email,
// limitador por IP para pedir enlaces y consumo del token con la cookie
// Asocia.Auth. Nada de redirecciones: React recibe el resultado.
public static class AuthEndpoints
{
    public static RouteGroupBuilder MapAuthApi(this RouteGroupBuilder api)
    {
        api.MapGet("/auth/csrf", GetCsrfAsync)
            .AllowAnonymous()
            .WithName("AuthCsrf")
            .WithTags("Auth")
            .Produces<CsrfResponse>(StatusCodes.Status200OK);

        api.MapPost("/auth/login-link", RequestLoginLinkAsync)
            .AllowAnonymous()
            .RequireRateLimiting(AuthModule.MagicLinkPolicy)
            .WithName("AuthLoginLink")
            .WithTags("Auth")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        api.MapPost("/auth/verify", VerifyAsync)
            .AllowAnonymous()
            .WithName("AuthVerify")
            .WithTags("Auth")
            .Produces<MeResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        api.MapPost("/auth/logout", LogoutAsync)
            .WithName("AuthLogout")
            .WithTags("Auth")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        api.MapGet("/me", GetMeAsync)
            .WithName("MeGet")
            .WithTags("Auth")
            .Produces<MeResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return api;
    }

    // El token viaja en el cuerpo, no en una cookie legible por JavaScript.
    // La cookie de antiforgery que lo acompana la pone GetAndStoreTokens.
    private static IResult GetCsrfAsync(HttpContext http, IAntiforgery antiforgery)
    {
        var tokens = antiforgery.GetAndStoreTokens(http);
        return Results.Ok(new CsrfResponse(tokens.RequestToken ?? ""));
    }

    // Responde 202 siempre que el email tiene forma valida, exista o no el
    // socio, para no poder averiguar quien esta en el registro. El vacio y
    // el formato invalido son errores de validacion y no revelan nada.
    private static IResult RequestLoginLinkAsync(
        LoginLinkRequest request,
        LoginRequestQueue queue,
        ILoggerFactory loggers)
    {
        var email = (request.Email ?? "").Trim().ToLowerInvariant();
        if (email.Length == 0)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["email"] = ["required"],
            });
        }

        if (!IsPlausibleEmail(email))
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["email"] = ["email"],
            });
        }

        if (!queue.TryEnqueue(email))
        {
            loggers.CreateLogger(typeof(AuthEndpoints))
                .LogWarning("Cola de login llena; se descarta una peticion.");
        }

        return Results.Accepted();
    }

    private static async Task<IResult> VerifyAsync(
        VerifyRequest request,
        IMemberSignInService signIn,
        CancellationToken ct)
    {
        var token = (request.Token ?? "").Trim();
        if (token.Length == 0)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["token"] = ["required"],
            });
        }

        var signedIn = await signIn.SignInWithMagicLinkAsync(token, ct);
        if (signedIn is null)
        {
            return ApiResults.Problem(
                StatusCodes.Status400BadRequest, ApiErrorCodes.AuthLinkInvalid);
        }

        return Results.Ok(MeMapper.ToResponse(signedIn));
    }

    private static async Task<IResult> LogoutAsync(IMemberSignInService signIn)
    {
        await signIn.SignOutAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> GetMeAsync(
        ICurrentMember current,
        IMemberSignInService signIn,
        CancellationToken ct)
    {
        var memberId = current.MemberId;
        if (memberId is null)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        var signedIn = await signIn.FindAsync(memberId.Value, ct);
        return signedIn is null
            ? ApiResults.Unauthorized(ApiErrorCodes.AuthRequired)
            : Results.Ok(MeMapper.ToResponse(signedIn));
    }

    private static bool IsPlausibleEmail(string value) =>
        value.Length is >= 3 and <= 254 && MailAddress.TryCreate(value, out _);
}
