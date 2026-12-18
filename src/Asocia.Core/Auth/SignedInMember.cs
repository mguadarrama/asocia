using Asocia.Core.Members;

namespace Asocia.Core.Auth;

// Socio que acaba de entrar o que ya tiene sesion, con sus roles ordenados.
// Lo usan el inicio de sesion de la web y los endpoints de la API para que
// el resultado sea exactamente el mismo en los dos sitios.
public sealed record SignedInMember(Member Member, IReadOnlyList<AppRole> Roles);
