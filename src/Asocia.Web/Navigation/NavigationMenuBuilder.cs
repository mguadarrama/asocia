using Asocia.Web.Auth;
using Asocia.Web.Resources.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Navigation;

// Un enlace ya resuelto: texto traducido, si es la pagina actual y su
// contador (null si no se pinta).
public sealed record NavigationLink(NavigationItem Item, string Text, bool IsCurrent, int? Count);

// Una seccion del panel. Heading es null cuando no lleva encabezado.
public sealed record NavigationSectionModel(
    NavigationSection Section,
    string? Heading,
    IReadOnlyList<NavigationLink> Links);

// Un grupo de primer nivel. Title es null para Main (enlaces sueltos).
public sealed record NavigationGroupModel(
    NavigationGroup Group,
    string? Title,
    IReadOnlyList<NavigationSectionModel> Sections,
    bool IsCurrent,
    bool IsDropdown);

// Construye el menu visible para el usuario actual. Vive fuera de la vista
// para que el marcado sea solo presentacion y para poder reutilizarlo.
public static class NavigationMenuBuilder
{
    private static readonly NavigationSection[] SectionOrder =
        [NavigationSection.None, NavigationSection.Treasury, NavigationSection.Association];

    public static async Task<IReadOnlyList<NavigationGroupModel>> BuildAsync(
        IEnumerable<NavigationItem> items,
        HttpContext context,
        IAuthorizationService authorization,
        IStringLocalizerFactory localizerFactory,
        IStringLocalizer<SharedText> shared,
        CancellationToken cancellationToken = default)
    {
        var visible = new List<NavigationItem>();
        foreach (var item in items.OrderBy(i => i.Order).ThenBy(i => i.Url, StringComparer.Ordinal))
        {
            if (item.Policy is not null
                && !(await authorization.AuthorizeAsync(context.User, item.Policy)).Succeeded)
            {
                continue;
            }

            visible.Add(item);
        }

        // Los contadores solo se calculan para quien puede ver tesoreria y
        // una sola vez por peticion y por tipo de contador.
        var canSeeBadges = (await authorization.AuthorizeAsync(context.User, Policies.Treasury)).Succeeded;
        var counts = new Dictionary<Type, int?>();

        var groups = new List<NavigationGroupModel>();
        foreach (var group in Enum.GetValues<NavigationGroup>())
        {
            var groupItems = visible.Where(i => i.Group == group).ToList();
            if (groupItems.Count == 0)
            {
                continue;
            }

            var sections = new List<NavigationSectionModel>();
            foreach (var section in SectionOrder)
            {
                var sectionItems = groupItems.Where(i => i.Section == section).ToList();
                if (sectionItems.Count == 0)
                {
                    continue;
                }

                var links = new List<NavigationLink>(sectionItems.Count);
                foreach (var item in sectionItems)
                {
                    int? count = null;
                    if (canSeeBadges && item.BadgeType is not null)
                    {
                        if (!counts.TryGetValue(item.BadgeType, out count))
                        {
                            var badge = context.RequestServices.GetService(item.BadgeType) as INavigationBadge;
                            count = badge is null
                                ? null
                                : await badge.GetCountAsync(context, cancellationToken);
                            counts[item.BadgeType] = count;
                        }
                    }

                    links.Add(new NavigationLink(
                        item,
                        localizerFactory.Create(item.ResourceType)[item.TextKey].Value,
                        IsCurrent(context.Request.Path, item.Url),
                        count is > 0 ? count : null));
                }

                sections.Add(new NavigationSectionModel(section, SectionHeading(section, shared), links));
            }

            var isDropdown = group != NavigationGroup.Main;
            groups.Add(new NavigationGroupModel(
                group,
                isDropdown ? GroupTitle(group, shared) : null,
                sections,
                sections.Any(s => s.Links.Any(l => l.IsCurrent)),
                isDropdown));
        }

        return groups;
    }

    // La ruta actual coincide con la del enlace. Se ignoran la barra final
    // y el segmento /Index de las paginas indice.
    public static bool IsCurrent(PathString path, string url)
    {
        var current = Normalize(path.Value);
        var target = Normalize(url);
        return string.Equals(current, target, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string? value)
    {
        var normalized = (value ?? "/").Trim();
        if (normalized.Length == 0)
        {
            return "/";
        }

        normalized = normalized.TrimEnd('/');
        if (normalized.EndsWith("/Index", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[..^"/Index".Length];
        }

        return normalized.Length == 0 ? "/" : normalized;
    }

    private static string GroupTitle(NavigationGroup group, IStringLocalizer<SharedText> shared) =>
        group switch
        {
            NavigationGroup.Treasury => shared["Nav_Group_Treasury"].Value,
            NavigationGroup.Settings => shared["Nav_Group_Settings"].Value,
            _ => "",
        };

    private static string? SectionHeading(
        NavigationSection section,
        IStringLocalizer<SharedText> shared) =>
        section switch
        {
            NavigationSection.Treasury => shared["Nav_Section_Treasury"].Value,
            NavigationSection.Association => shared["Nav_Section_Association"].Value,
            _ => null,
        };
}
