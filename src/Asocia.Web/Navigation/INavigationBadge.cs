namespace Asocia.Web.Navigation;

// Contador opcional de una entrada del menu. Devuelve null cuando no hay
// nada que contar; el menu solo pinta el numero si es mayor que cero.
public interface INavigationBadge
{
    Task<int?> GetCountAsync(HttpContext context, CancellationToken cancellationToken);
}
