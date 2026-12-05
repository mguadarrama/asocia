namespace Asocia.Web.Api.Public;

// Lo que necesita la portada publica de "/": nombre y logo de la
// asociacion, texto de presentacion en el idioma pedido (con el otro como
// respaldo) y datos de contacto. Nada interno ni de socios.
public sealed record PublicHomeResponse(
    string AssociationName,
    string? ShortName,
    bool HasLogo,
    string? Presentation,
    string? ContactEmail,
    string? Phone,
    string? Address);
