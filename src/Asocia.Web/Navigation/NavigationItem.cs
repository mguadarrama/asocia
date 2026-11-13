namespace Asocia.Web.Navigation;

// Una entrada del menu. Cada modulo registra las suyas con
// services.AddSingleton(new NavigationItem(...)) dentro de su AddXxx.
// El layout las muestra en el orden de Order y solo ensena las que el
// usuario puede ver segun su politica.
public sealed record NavigationItem(string Url, Type ResourceType, string TextKey, string? Policy, int Order);
