namespace Asocia.Web.Auth;

public static class AuthSchemes
{
    public const string Cookie = "Asocia.Auth";

    // React es la unica interfaz desde la tarea 242b: la redireccion de la
    // cookie lleva a la app. El parametro de vuelta lo llama "returnTo", que
    // es el que entiende LoginPage y valida safeReturnTo.
    public const string LoginPath = "/app/login";

    public const string ReturnUrlParameter = "returnTo";
}
