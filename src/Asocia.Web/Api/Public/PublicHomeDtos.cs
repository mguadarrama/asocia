namespace Asocia.Web.Api.Public;

// Lo que necesita la portada publica de "/": nombre y logo de la
// asociacion, texto de presentacion en el idioma pedido (con el otro como
// respaldo) y datos de contacto. El email y el telefono no se devuelven
// aqui: solo se dicen si existen, y quien los quiere los pide a
// "/public/contact/reveal" pulsando un boton (tarea 259).
public sealed record PublicHomeResponse(
    string AssociationName,
    string? ShortName,
    bool HasLogo,
    string? Presentation,
    bool HasContactEmail,
    bool HasPhone,
    string? Address);

// Respuesta de "/public/contact/reveal": solo los datos que la asociacion
// tiene configurados (null si no hay).
public sealed record PublicContactResponse(
    string? Email,
    string? Phone);
