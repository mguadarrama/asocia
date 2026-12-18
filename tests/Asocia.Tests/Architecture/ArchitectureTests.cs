using System.Reflection;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Modules;

namespace Asocia.Tests.Architecture;

// Reglas de la arquitectura hexagonal (AGENTS.md, sección 5), comprobadas con
// reflexión y sin paquetes nuevos. Las comprobaciones por módulo se amplían
// en cada tarea de la transición (271–276).
public sealed class ArchitectureTests
{
    private static readonly Assembly CoreAssembly = typeof(AssociationSettings).Assembly;
    private static readonly Assembly InfrastructureAssembly = typeof(AsociaDbContext).Assembly;
    private static readonly Assembly WebAssembly = typeof(SettingsModule).Assembly;

    private static readonly string[] ForbiddenInCore =
    [
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
    ];

    private const BindingFlags AllDeclared =
        BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    // Interfaces de Core/Settings que todavía no son casos de uso de Core.
    // ISystemAccountManagementService adapta SystemAccountService, que es de
    // Members: se mueve con ese módulo (tarea 272).
    private static readonly HashSet<Type> PendingSettingsCommands =
    [
        typeof(ISystemAccountManagementService),
    ];

    [Fact]
    public void Core_DoesNotReferenceEntityFrameworkOrAspNetCoreAssemblies()
    {
        var forbidden = CoreAssembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? "")
            .Where(IsForbiddenInCore)
            .ToList();

        Assert.True(forbidden.Count == 0, "Asocia.Core referencia: " + string.Join(", ", forbidden));
    }

    [Fact]
    public void CoreTypes_DoNotUseEntityFrameworkOrAspNetCoreTypes()
    {
        var offenders = CoreAssembly.GetTypes()
            .SelectMany(type => ReferencedTypes(type)
                .Where(used => IsForbiddenInCore(used.Namespace))
                .Select(used => $"{type.FullName} → {used.FullName}"))
            .Distinct()
            .ToList();

        Assert.True(offenders.Count == 0, string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void Web_OnlyModulesReceiveAsociaDbContextInConstructors()
    {
        var offenders = WebAssembly.GetTypes()
            .Where(type => type.Namespace is not { } ns
                || !(ns == "Asocia.Web.Modules" || ns.StartsWith("Asocia.Web.Modules.", StringComparison.Ordinal)))
            .Where(type => type
                .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Any(ctor => ctor.GetParameters().Any(p => p.ParameterType == typeof(AsociaDbContext))))
            .Select(type => type.FullName)
            .ToList();

        Assert.True(offenders.Count == 0, "Reciben AsociaDbContext fuera de Modules: " + string.Join(", ", offenders));
    }

    [Fact]
    public void Settings_CommandServicesAreImplementedInCore()
    {
        var commands = SettingsCommandInterfaces();
        Assert.Contains(typeof(IAssociationSettingsService), commands);
        Assert.Contains(typeof(IPrivacySettingsService), commands);
        Assert.Contains(typeof(IRoleAssignmentService), commands);

        var inInfrastructure = InfrastructureAssembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false }
                && type.Namespace == "Asocia.Infrastructure.Settings")
            .SelectMany(type => type.GetInterfaces()
                .Where(commands.Contains)
                .Select(contract => $"{type.FullName} : {contract.Name}"))
            .ToList();
        Assert.True(
            inInfrastructure.Count == 0,
            "Casos de uso de Settings en Infrastructure: " + string.Join(", ", inInfrastructure));

        var missingInCore = commands
            .Where(contract => !CoreAssembly.GetTypes().Any(
                type => type is { IsClass: true, IsAbstract: false } && contract.IsAssignableFrom(type)))
            .Select(contract => contract.Name)
            .ToList();
        Assert.True(
            missingInCore.Count == 0,
            "Sin caso de uso en Core: " + string.Join(", ", missingInCore));
    }

    // Puertos de entrada de Settings: I<Algo>Service, salvo las lecturas
    // (I<Algo>QueryService) y lo que aún está pendiente de mover.
    private static HashSet<Type> SettingsCommandInterfaces() =>
        CoreAssembly.GetTypes()
            .Where(type => type.IsInterface
                && type.Namespace == "Asocia.Core.Settings"
                && type.Name.EndsWith("Service", StringComparison.Ordinal)
                && !type.Name.EndsWith("QueryService", StringComparison.Ordinal)
                && !PendingSettingsCommands.Contains(type))
            .ToHashSet();

    private static bool IsForbiddenInCore(string? name) =>
        name is not null
        && ForbiddenInCore.Any(prefix =>
            name == prefix || name.StartsWith(prefix + ".", StringComparison.Ordinal));

    // Tipos que aparecen en la firma de un tipo: base, interfaces, campos,
    // propiedades, eventos, constructores, métodos y atributos, con sus
    // argumentos genéricos. Lo que solo se usa dentro de los métodos lo
    // cubre la comprobación de ensamblados referenciados.
    private static IEnumerable<Type> ReferencedTypes(Type type)
    {
        var direct = new List<Type?> { type.BaseType };
        direct.AddRange(type.GetInterfaces());
        direct.AddRange(type.GetCustomAttributesData().Select(a => a.AttributeType));
        direct.AddRange(type.GetFields(AllDeclared).Select(f => f.FieldType));
        direct.AddRange(type.GetProperties(AllDeclared).Select(p => p.PropertyType));
        direct.AddRange(type.GetEvents(AllDeclared).Select(e => e.EventHandlerType));
        foreach (var method in type.GetMethods(AllDeclared).Cast<MethodBase>()
            .Concat(type.GetConstructors(AllDeclared)))
        {
            if (method is MethodInfo info)
            {
                direct.Add(info.ReturnType);
            }

            direct.AddRange(method.GetParameters().Select(p => p.ParameterType));
            direct.AddRange(method.GetCustomAttributesData().Select(a => a.AttributeType));
        }

        return direct.OfType<Type>().SelectMany(Expand);
    }

    private static IEnumerable<Type> Expand(Type type)
    {
        if (type.HasElementType && type.GetElementType() is { } element)
        {
            foreach (var inner in Expand(element))
            {
                yield return inner;
            }

            yield break;
        }

        yield return type;
        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments().SelectMany(Expand))
            {
                yield return argument;
            }
        }
    }
}
