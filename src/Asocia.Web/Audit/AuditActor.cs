using System.Globalization;
using System.Security.Claims;

namespace Asocia.Web.Audit;

// Datos de quien actua que necesita el registro, sacados de la sesion. Vive
// en un solo sitio para que el filtro del Admin y los endpoints que registran
// acciones propias usen exactamente lo mismo.
public static class AuditActor
{
    public static int? MemberId(HttpContext context) =>
        int.TryParse(
            context.User.FindFirstValue(ClaimTypes.NameIdentifier),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var id)
            ? id
            : null;

    // Ordenados para que la entrada sea estable entre peticiones.
    public static string Roles(HttpContext context) =>
        string.Join(
            ",",
            context.User.FindAll(ClaimTypes.Role)
                .Select(claim => claim.Value)
                .Order(StringComparer.Ordinal));
}
