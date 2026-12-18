using Asocia.Core.Members;

namespace Asocia.Core.Auth;

// Acceso a datos del inicio de sesion. La web firma la cookie (necesita la
// peticion HTTP); lo que se guarda y se lee de la base de datos va aqui.
public interface IMemberLoginService
{
    // Marca LastLoginAtUtc del socio que acaba de consumir su enlace magico
    // y devuelve sus roles ordenados.
    Task<IReadOnlyList<AppRole>> RecordLoginAsync(Member member, CancellationToken ct = default);

    // Lee el socio y sus roles ordenados para responder a /me. Null si ya
    // no existe.
    Task<SignedInMember?> FindAsync(int memberId, CancellationToken ct = default);
}
