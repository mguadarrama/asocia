namespace Asocia.Web.Navigation;

// Grupo de primer nivel del menu. Main se pinta como enlaces sueltos;
// Treasury y Settings, como desplegables.
public enum NavigationGroup
{
    Main,
    Treasury,
    Settings,
}

// Seccion dentro de un desplegable. None es la lista sin encabezado.
public enum NavigationSection
{
    None,
    Treasury,
    Association,
}

// Una entrada del menu. Cada modulo registra las suyas con
// services.AddSingleton(new NavigationItem(...)) dentro de su AddXxx.
// El layout las agrupa por NavigationGroup y solo ensena las que el
// usuario puede ver segun su politica. BadgeType, si no es null, es un
// INavigationBadge registrado por el modulo para el contador de la entrada.
public sealed record NavigationItem(
    string Url,
    Type ResourceType,
    string TextKey,
    string? Policy,
    int Order,
    NavigationGroup Group = NavigationGroup.Main,
    NavigationSection Section = NavigationSection.None,
    Type? BadgeType = null,
    bool SeparatorBefore = false);
