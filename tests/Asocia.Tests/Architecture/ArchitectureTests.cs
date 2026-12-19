using System.Reflection;
using Asocia.Core.Audit;
using Asocia.Core.Auth;
using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Common;
using Asocia.Core.Email;
using Asocia.Core.Fees;
using Asocia.Core.Home;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Modules;

namespace Asocia.Tests.Architecture;

// Reglas de la arquitectura hexagonal (AGENTS.md, sección 5), comprobadas con
// reflexión y sin paquetes nuevos. Desde la tarea 276 son estrictas: miran
// todos los módulos de Core con sus subespacios (Asocia.Core.<Módulo>.*) y
// cualquier puerto nuevo que Infrastructure o Web implementen tiene que
// encajar en una categoría conocida o hacer fallar el test.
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

    // Puertos de entrada que son lecturas aunque se llamen «…Service»: se
    // quedan en Infrastructure como adaptadores de lectura (CQRS ligero).
    private static readonly HashSet<Type> ReadServices =
    [
        typeof(IMemberDirectoryService),
        typeof(IMemberDataExportService),
        typeof(IBankMovementService),
        typeof(IHomeSummaryService),
    ];

    // Casos de uso que no se llaman «…Service» y tienen que vivir en Core.
    private static readonly HashSet<Type> OtherCommandPorts =
    [
        typeof(IBankStatementImporter),
        typeof(IMemberAnonymizer),
    ];

    // Única excepción que queda: un puerto de comandos implementado fuera de
    // Core. IMemberLoginService (tarea 262) apunta LastLoginAtUtc sobre la
    // ficha que MagicLinkService ya ha cargado en el DbContext del scope y
    // lee los roles; el encargo de la 276 lo deja tal cual. Pasarlo a Core
    // pide un método de IMemberRepository para adjuntar una ficha suelta.
    private static readonly HashSet<Type> CommandPortsOutsideCore =
    [
        typeof(IMemberLoginService),
    ];

    // Puertos de salida que no son repositorios ni lecturas: adaptadores
    // externos (SMTP, IMAP, ficheros, PDF, Data Protection, opciones, log,
    // reloj y textos .resx de Web) y lecturas de apoyo con nombre propio.
    private static readonly HashSet<Type> OutputPorts =
    [
        // Common
        typeof(IUnitOfWork),
        typeof(IUnitOfWorkTransaction),

        // Settings
        typeof(IAssociationClock),
        typeof(IAssociationLogoStorage),
        typeof(IAssociationSettingsProvider),

        // Members
        typeof(IMemberInvitationLink),
        typeof(IMemberInvitationEmail),
        typeof(IMemberEmailChangeNotifier),
        typeof(IMemberPersonalDataEraser),

        // Fees
        typeof(IReceiptIssuerProvider),
        typeof(IReceiptPdfGenerator),

        // Ledger
        typeof(IAccountStatementReport),
        typeof(IDocumentStorage),
        typeof(IInboxClient),
        typeof(IInboxSession),
        typeof(IInboxMonitor),
        typeof(IInboxSenderDirectory),
        typeof(IInboxSettings),

        // Banking
        typeof(IBankStatementParser),

        // Email: transporte, cifrado, ajustes, aviso al despachador, códigos
        // de error, log y plantillas. IEmailQueue lo implementa en Core
        // OutboxEmailQueue; el stub LoggingEmailQueue de PlatformModule solo
        // sirve mientras EmailModule no sustituye el registro.
        typeof(IEmailTransport),
        typeof(IEmailBodyProtector),
        typeof(IEmailOutboxSettings),
        typeof(IOutboxNotifier),
        typeof(IEmailSendErrorClassifier),
        typeof(IEmailOutboxMonitor),
        typeof(IEmailComposer),
        typeof(IEmailQueue),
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
        var commands = CommandInterfaces("Settings");
        Assert.Contains(typeof(IAssociationSettingsService), commands);
        Assert.Contains(typeof(IPrivacySettingsService), commands);
        Assert.Contains(typeof(IRoleAssignmentService), commands);
        Assert.Contains(typeof(ISystemAccountManagementService), commands);

        AssertImplementedOnlyInCore("Settings", commands);
    }

    [Fact]
    public void Members_CommandServicesAreImplementedInCore()
    {
        var commands = CommandInterfaces("Members");
        Assert.Contains(typeof(IMemberAnonymizer), commands);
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
                && InModule(type, "Members")
                && (type.Name.EndsWith("Repository", StringComparison.Ordinal)
                    || type.Name.EndsWith("QueryService", StringComparison.Ordinal)
                    || ReadServices.Contains(type)))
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
        var commands = CommandInterfaces("Fees");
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
                && InModule(type, "Fees")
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
        var commands = CommandInterfaces("Ledger");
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
                && InModule(type, "Ledger")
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
    // subespacios (Reconciliation, Matching): CommandInterfaces los incluye.
    // El importador es un caso de uso aunque no se llame «…Service».
    [Fact]
    public void Banking_CommandServicesAreImplementedInCore()
    {
        var commands = CommandInterfaces("Banking");
        Assert.Contains(typeof(IBankAccountService), commands);
        Assert.Contains(typeof(IPaymentReconciliationService), commands);
        Assert.Contains(typeof(IReconciliationReviewService), commands);
        Assert.Contains(typeof(IBankStatementImporter), commands);
        Assert.DoesNotContain(typeof(IBankMovementService), commands);

        AssertImplementedOnlyInCore("Banking", commands);
    }

    [Fact]
    public void Banking_RepositoriesReadsAndParsersAreImplementedInInfrastructure()
    {
        var ports = CoreAssembly.GetTypes()
            .Where(type => type.IsInterface && InModule(type, "Banking"))
            .Where(type => type.Name.EndsWith("Repository", StringComparison.Ordinal)
                || type.Name.EndsWith("QueryService", StringComparison.Ordinal)
                || ReadServices.Contains(type))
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

    [Fact]
    public void Auth_Email_Audit_UseCasesLiveInCore()
    {
        Assert.Contains(typeof(IMagicLinkService), CommandInterfaces("Auth"));
        Assert.Contains(typeof(IOutboxService), CommandInterfaces("Email"));
        AssertImplementedOnlyInCore("Auth", [typeof(IMagicLinkService)]);
        AssertImplementedOnlyInCore("Email", [typeof(IOutboxService)]);
        AssertImplementedOnlyInCore("Audit", [typeof(IAuditLog)]);

        Type[] useCases =
        [
            typeof(MagicLinkService),
            typeof(OutboxEmailQueue),
            typeof(OutboxProcessor),
            typeof(OutboxService),
            typeof(AuditLog),
        ];
        Assert.All(useCases, type => Assert.Equal(CoreAssembly, type.Assembly));
        Assert.DoesNotContain(
            InfrastructureAssembly.GetTypes(),
            type => useCases.Any(useCase => useCase.Name == type.Name));
    }

    [Fact]
    public void Auth_Email_Audit_Home_PortsAreImplementedInInfrastructure()
    {
        Type[] ports =
        [
            typeof(IMagicLinkTokenRepository),
            typeof(IEmailOutboxRepository),
            typeof(IOutboxQueryService),
            typeof(IAuditRepository),
            typeof(IAuditQueryService),
            typeof(IHomeSummaryService),
        ];

        Assert.All(ports, port => Assert.Contains(
            InfrastructureAssembly.GetTypes(),
            type => type is { IsClass: true, IsAbstract: false } && port.IsAssignableFrom(type)));
    }

    // Regla general: ningún puerto de comandos de Core (en cualquier módulo
    // o subespacio) se implementa en Infrastructure ni en Web, y todos tienen
    // su caso de uso en Core. La única excepción está en
    // CommandPortsOutsideCore, con su motivo.
    [Fact]
    public void AllCommandPorts_AreImplementedOnlyInCore()
    {
        var commands = CoreAssembly.GetTypes()
            .Where(type => type.Namespace?.StartsWith("Asocia.Core.", StringComparison.Ordinal) == true
                && IsCommandPort(type)
                && !CommandPortsOutsideCore.Contains(type))
            .ToHashSet();
        Assert.Contains(typeof(IMagicLinkService), commands);
        Assert.Contains(typeof(IPaymentReconciliationService), commands);

        AssertImplementedOnlyInCore("Core", commands);

        var inWeb = WebAssembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .SelectMany(type => type.GetInterfaces()
                .Where(commands.Contains)
                .Select(contract => $"{type.FullName} : {contract.Name}"))
            .ToList();
        Assert.True(inWeb.Count == 0, "Casos de uso en Web: " + string.Join(", ", inWeb));
    }

    // Lo que Infrastructure y Web implementan de Core solo pueden ser
    // adaptadores: repositorios, unidad de trabajo, lecturas (QueryService y
    // ReadServices) y los puertos de salida de OutputPorts. Un puerto nuevo
    // sin clasificar hace fallar el test.
    [Fact]
    public void InfrastructureAndWeb_OnlyImplementAdapterPorts()
    {
        var offenders = InfrastructureAssembly.GetTypes()
            .Concat(WebAssembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .SelectMany(type => type.GetInterfaces()
                .Where(contract => contract.Assembly == CoreAssembly && !IsAdapterPort(contract))
                .Select(contract => $"{type.FullName} : {contract.FullName}"))
            .ToList();

        Assert.True(offenders.Count == 0, "Puertos sin clasificar: " + string.Join(", ", offenders));
    }

    // Toda interfaz de repositorio o de lectura de Core tiene su adaptador
    // en Infrastructure.
    [Fact]
    public void AllRepositoriesAndReads_HaveAnInfrastructureAdapter()
    {
        var missing = CoreAssembly.GetTypes()
            .Where(type => type.IsInterface
                && (type.Name.EndsWith("Repository", StringComparison.Ordinal)
                    || type.Name.EndsWith("QueryService", StringComparison.Ordinal)
                    || ReadServices.Contains(type)))
            .Where(port => !InfrastructureAssembly.GetTypes().Any(
                type => type is { IsClass: true, IsAbstract: false } && port.IsAssignableFrom(type)))
            .Select(port => port.FullName)
            .ToList();

        Assert.True(missing.Count == 0, "Sin adaptador en Infrastructure: " + string.Join(", ", missing));
    }

    // Las excepciones no se pueden quedar obsoletas: cada una sigue siendo
    // un puerto de comandos sin caso de uso en Core.
    [Fact]
    public void CommandPortsOutsideCore_AreStillNeeded()
    {
        Assert.All(CommandPortsOutsideCore, port =>
        {
            Assert.True(IsCommandPort(port), port.Name);
            Assert.DoesNotContain(
                CoreAssembly.GetTypes(),
                type => type is { IsClass: true, IsAbstract: false } && port.IsAssignableFrom(type));
        });
    }

    private static bool IsAdapterPort(Type contract) =>
        contract.Name.EndsWith("Repository", StringComparison.Ordinal)
        || contract.Name.EndsWith("QueryService", StringComparison.Ordinal)
        || ReadServices.Contains(contract)
        || OutputPorts.Contains(contract)
        || CommandPortsOutsideCore.Contains(contract);

    // Cierto si el tipo es del módulo o de uno de sus subespacios
    // (Asocia.Core.Banking y Asocia.Core.Banking.Reconciliation, por ejemplo).
    private static bool InModule(Type type, string module) =>
        type.Namespace is { } ns
        && (ns == "Asocia.Core." + module
            || ns.StartsWith("Asocia.Core." + module + ".", StringComparison.Ordinal));

    // Puertos de comandos: I<Algo>Service (salvo I<Algo>QueryService y las
    // lecturas de ReadServices) y los casos de uso con otro nombre.
    private static bool IsCommandPort(Type type) =>
        type.IsInterface
        && ((type.Name.EndsWith("Service", StringComparison.Ordinal)
                && !type.Name.EndsWith("QueryService", StringComparison.Ordinal)
                && !ReadServices.Contains(type))
            || OtherCommandPorts.Contains(type));

    // Puertos de comandos de un módulo, con sus subespacios.
    private static HashSet<Type> CommandInterfaces(string module) =>
        CoreAssembly.GetTypes()
            .Where(type => InModule(type, module) && IsCommandPort(type))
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
