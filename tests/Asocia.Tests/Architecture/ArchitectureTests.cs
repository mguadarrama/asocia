using System.Reflection;
using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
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

    // Puertos de entrada de Members que son lecturas con nombre «…Service»:
    // se quedan en Infrastructure como adaptadores de lectura (CQRS ligero).
    private static readonly HashSet<Type> MembersReadServices =
    [
        typeof(IMemberDirectoryService),
        typeof(IMemberDataExportService),
    ];

    // Puerto de entrada de Banking que es solo lectura con nombre
    // «…Service»: se queda en Infrastructure como adaptador de lectura.
    private static readonly HashSet<Type> BankingReadServices =
    [
        typeof(IBankMovementService),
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
        var commands = CommandInterfaces("Settings", []);
        Assert.Contains(typeof(IAssociationSettingsService), commands);
        Assert.Contains(typeof(IPrivacySettingsService), commands);
        Assert.Contains(typeof(IRoleAssignmentService), commands);
        Assert.Contains(typeof(ISystemAccountManagementService), commands);

        AssertImplementedOnlyInCore("Settings", commands);
    }

    [Fact]
    public void Members_CommandServicesAreImplementedInCore()
    {
        var commands = CommandInterfaces("Members", MembersReadServices);
        commands.Add(typeof(IMemberAnonymizer));
        Assert.Contains(typeof(IMemberRegistryService), commands);
        Assert.Contains(typeof(IMemberEnrollmentService), commands);
        Assert.Contains(typeof(IMemberInvitationService), commands);
        Assert.Contains(typeof(ICapitalContributionService), commands);

        AssertImplementedOnlyInCore("Members", commands);
    }

    [Fact]
    public void Members_RepositoriesAndReadsAreImplementedInInfrastructure()
    {
        var ports = CoreAssembly.GetTypes()
            .Where(type => type.IsInterface
                && type.Namespace == "Asocia.Core.Members"
                && (type.Name.EndsWith("Repository", StringComparison.Ordinal)
                    || type.Name.EndsWith("QueryService", StringComparison.Ordinal)
                    || MembersReadServices.Contains(type)))
            .ToList();
        Assert.Contains(typeof(IMemberRepository), ports);
        Assert.Contains(typeof(ICapitalContributionRepository), ports);
        Assert.Contains(typeof(ICapitalContributionQueryService), ports);

        var missing = ports
            .Where(port => !InfrastructureAssembly.GetTypes().Any(
                type => type is { IsClass: true, IsAbstract: false } && port.IsAssignableFrom(type)))
            .Select(port => port.Name)
            .ToList();
        Assert.True(missing.Count == 0, "Sin adaptador en Infrastructure: " + string.Join(", ", missing));
    }

    [Fact]
    public void Fees_CommandServicesAreImplementedInCore()
    {
        var commands = CommandInterfaces("Fees", []);
        Assert.Contains(typeof(IFeeChargeService), commands);
        Assert.Contains(typeof(IFeeTypeService), commands);
        Assert.Contains(typeof(IReceiptService), commands);
        Assert.Contains(typeof(IRecurringFeeService), commands);

        AssertImplementedOnlyInCore("Fees", commands);
    }

    [Fact]
    public void Fees_RepositoriesReadsAndOutputPortsAreImplementedInInfrastructure()
    {
        var ports = CoreAssembly.GetTypes()
            .Where(type => type.IsInterface
                && type.Namespace == "Asocia.Core.Fees"
                && (type.Name.EndsWith("Repository", StringComparison.Ordinal)
                    || type.Name.EndsWith("QueryService", StringComparison.Ordinal)))
            .Append(typeof(IReceiptIssuerProvider))
            .Append(typeof(IReceiptPdfGenerator))
            .ToList();
        Assert.Contains(typeof(IFeeChargeRepository), ports);
        Assert.Contains(typeof(IFeeTypeRepository), ports);
        Assert.Contains(typeof(IReceiptRepository), ports);
        Assert.Contains(typeof(IFeeChargeQueryService), ports);
        Assert.Contains(typeof(IFeeTypeQueryService), ports);
        Assert.Contains(typeof(IReceiptQueryService), ports);

        var missing = ports
            .Where(port => !InfrastructureAssembly.GetTypes().Any(
                type => type is { IsClass: true, IsAbstract: false } && port.IsAssignableFrom(type)))
            .Select(port => port.Name)
            .ToList();
        Assert.True(missing.Count == 0, "Sin adaptador en Infrastructure: " + string.Join(", ", missing));
    }

    // La sincronización de recibos (emite, anula y reparte los números
    // correlativos) es lógica de dominio: vive en Core, no en Infrastructure.
    [Fact]
    public void Fees_ReceiptSynchronizerLivesInCore()
    {
        Assert.Equal(CoreAssembly, typeof(ReceiptSynchronizer).Assembly);
        Assert.DoesNotContain(
            InfrastructureAssembly.GetTypes(),
            type => type.Name == nameof(ReceiptSynchronizer));
    }

    [Fact]
    public void Ledger_CommandServicesAreImplementedInCore()
    {
        var commands = CommandInterfaces("Ledger", []);
        Assert.Contains(typeof(ICashBookService), commands);
        Assert.Contains(typeof(ICashAccountService), commands);
        Assert.Contains(typeof(ILedgerCategoryService), commands);
        Assert.Contains(typeof(ICategorizationService), commands);
        Assert.Contains(typeof(ISupportingDocumentService), commands);
        Assert.Contains(typeof(ILedgerExportService), commands);

        AssertImplementedOnlyInCore("Ledger", commands);
    }

    [Fact]
    public void Ledger_RepositoriesReadsAndOutputPortsAreImplementedInInfrastructure()
    {
        var ports = CoreAssembly.GetTypes()
            .Where(type => type.IsInterface
                && type.Namespace == "Asocia.Core.Ledger"
                && (type.Name.EndsWith("Repository", StringComparison.Ordinal)
                    || type.Name.EndsWith("QueryService", StringComparison.Ordinal)))
            .Append(typeof(IDocumentStorage))
            .Append(typeof(IInboxClient))
            .Append(typeof(IInboxSenderDirectory))
            .Append(typeof(IInboxSettings))
            .Append(typeof(IInboxMonitor))
            .Append(typeof(IAccountStatementReport))
            .ToList();
        Assert.Contains(typeof(ICashMovementRepository), ports);
        Assert.Contains(typeof(ICashAccountRepository), ports);
        Assert.Contains(typeof(ILedgerCategoryRepository), ports);
        Assert.Contains(typeof(ICategoryRuleRepository), ports);
        Assert.Contains(typeof(ISupportingDocumentRepository), ports);
        Assert.Contains(typeof(ILedgerBankTransactionRepository), ports);
        Assert.Contains(typeof(ICashBookQueryService), ports);
        Assert.Contains(typeof(ILedgerMovementQueryService), ports);
        Assert.Contains(typeof(ISupportingDocumentQueryService), ports);
        Assert.Contains(typeof(ILedgerExportQueryService), ports);

        var missing = ports
            .Where(port => !InfrastructureAssembly.GetTypes().Any(
                type => type is { IsClass: true, IsAbstract: false } && port.IsAssignableFrom(type)))
            .Select(port => port.Name)
            .ToList();
        Assert.True(missing.Count == 0, "Sin adaptador en Infrastructure: " + string.Join(", ", missing));
    }

    // La decisión del buzón (remitentes autorizados, adjuntos admitidos y
    // archivado) es un caso de uso de Core; el IMAP, el estado en memoria y
    // el log son adaptadores.
    [Fact]
    public void Ledger_InboxProcessorLivesInCore()
    {
        Assert.Equal(CoreAssembly, typeof(InboxProcessor).Assembly);
        Assert.DoesNotContain(
            InfrastructureAssembly.GetTypes(),
            type => type.Name == nameof(InboxProcessor));
    }

    // Banking reparte sus puertos entre Asocia.Core.Banking y sus
    // subespacios (Reconciliation, Matching). El importador es un caso de
    // uso aunque no se llame «…Service».
    [Fact]
    public void Banking_CommandServicesAreImplementedInCore()
    {
        var commands = BankingInterfaces()
            .Where(type => type.Name.EndsWith("Service", StringComparison.Ordinal)
                && !type.Name.EndsWith("QueryService", StringComparison.Ordinal)
                && !BankingReadServices.Contains(type))
            .Append(typeof(IBankStatementImporter))
            .ToHashSet();
        Assert.Contains(typeof(IBankAccountService), commands);
        Assert.Contains(typeof(IPaymentReconciliationService), commands);
        Assert.Contains(typeof(IReconciliationReviewService), commands);

        AssertImplementedOnlyInCore("Banking", commands);
    }

    [Fact]
    public void Banking_RepositoriesReadsAndParsersAreImplementedInInfrastructure()
    {
        var ports = BankingInterfaces()
            .Where(type => type.Name.EndsWith("Repository", StringComparison.Ordinal)
                || type.Name.EndsWith("QueryService", StringComparison.Ordinal)
                || BankingReadServices.Contains(type))
            .Append(typeof(IBankStatementParser))
            .ToList();
        Assert.Contains(typeof(IBankMovementRepository), ports);
        Assert.Contains(typeof(IBankImportRepository), ports);
        Assert.Contains(typeof(IBankAccountRepository), ports);
        Assert.Contains(typeof(IPayerAliasRepository), ports);
        Assert.Contains(typeof(IBankAccountQueryService), ports);
        Assert.Contains(typeof(IBankStatementImportQueryService), ports);
        Assert.Contains(typeof(IPaymentCandidateQueryService), ports);
        Assert.Contains(typeof(IReconciliationReviewQueryService), ports);

        var missing = ports
            .Where(port => !InfrastructureAssembly.GetTypes().Any(
                type => type is { IsClass: true, IsAbstract: false } && port.IsAssignableFrom(type)))
            .Select(port => port.Name)
            .ToList();
        Assert.True(missing.Count == 0, "Sin adaptador en Infrastructure: " + string.Join(", ", missing));
    }

    // La importación sin duplicados y la conciliación son lógica de dominio:
    // en Infrastructure/Banking solo quedan adaptadores (repositorios EF,
    // lecturas y parsers).
    [Fact]
    public void Banking_UseCasesLiveInCore()
    {
        Type[] useCases =
        [
            typeof(BankStatementImporter),
            typeof(BankAccountService),
            typeof(PaymentReconciliationService),
            typeof(ReconciliationReviewService),
        ];
        Assert.All(useCases, type => Assert.Equal(CoreAssembly, type.Assembly));
        Assert.DoesNotContain(
            InfrastructureAssembly.GetTypes(),
            type => useCases.Any(useCase => useCase.Name == type.Name));
    }

    private static IEnumerable<Type> BankingInterfaces() =>
        CoreAssembly.GetTypes()
            .Where(type => type.IsInterface
                && type.Namespace is { } ns
                && (ns == "Asocia.Core.Banking" || ns.StartsWith("Asocia.Core.Banking.", StringComparison.Ordinal)));

    // Puertos de entrada de un módulo: I<Algo>Service, salvo las lecturas
    // (I<Algo>QueryService y las excepciones que se indiquen).
    private static HashSet<Type> CommandInterfaces(string module, HashSet<Type> reads) =>
        CoreAssembly.GetTypes()
            .Where(type => type.IsInterface
                && type.Namespace == "Asocia.Core." + module
                && type.Name.EndsWith("Service", StringComparison.Ordinal)
                && !type.Name.EndsWith("QueryService", StringComparison.Ordinal)
                && !reads.Contains(type))
            .ToHashSet();

    private static void AssertImplementedOnlyInCore(string module, HashSet<Type> commands)
    {
        var inInfrastructure = InfrastructureAssembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .SelectMany(type => type.GetInterfaces()
                .Where(commands.Contains)
                .Select(contract => $"{type.FullName} : {contract.Name}"))
            .ToList();
        Assert.True(
            inInfrastructure.Count == 0,
            $"Casos de uso de {module} en Infrastructure: " + string.Join(", ", inInfrastructure));

        var missingInCore = commands
            .Where(contract => !CoreAssembly.GetTypes().Any(
                type => type is { IsClass: true, IsAbstract: false } && contract.IsAssignableFrom(type)))
            .Select(contract => contract.Name)
            .ToList();
        Assert.True(
            missingInCore.Count == 0,
            "Sin caso de uso en Core: " + string.Join(", ", missingInCore));
    }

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
