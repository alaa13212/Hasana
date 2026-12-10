using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Hasana.Analyzers;

/// <summary>Reports services registered without an interface from a layer at or below theirs, and services that take concrete classes.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ServiceAnalyzer : DiagnosticAnalyzer
{
    private const string REGISTRATION_NAMESPACE = "Microsoft.Extensions.DependencyInjection";
    private const string HOSTED_SERVICE = "AddHostedService";
    private const string DB_CONTEXT = "Microsoft.EntityFrameworkCore.DbContext";

    private static readonly string[] LIFETIMES = ["Scoped", "Singleton", "Transient"];

    /// <summary>Each layer, named by its assembly name after the product prefix, with the layers its services may implement interfaces from.</summary>
    private static readonly Dictionary<string, string[]> LAYERS = new(StringComparer.Ordinal)
    {
        ["Domain"] = ["Domain"],
        ["Application"] = ["Domain", "Application"],
        ["Infrastructure"] = ["Domain", "Application", "Infrastructure"],
        ["Server.Apis"] = ["Domain", "Application", "Infrastructure"],
        ["Server"] = ["Domain", "Application", "Infrastructure", "Server.Apis"],
    };

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Descriptors.SERVICE_INTERFACE,
        Descriptors.CONCRETE_DEPENDENCY);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(Start);
    }

    private static void Start(CompilationStartAnalysisContext context)
    {
        INamedTypeSymbol? dbContext = context.Compilation.GetTypeByMetadataName(DB_CONTEXT);
        Registrations registrations = new();
        context.RegisterOperationAction(operationContext => AnalyzeRegistration(operationContext, registrations), OperationKind.Invocation);
        context.RegisterCompilationEndAction(endContext => AnalyzeDependencies(endContext, registrations, dbContext));
    }

    private static void AnalyzeRegistration(OperationAnalysisContext context, Registrations registrations)
    {
        IMethodSymbol method = ((IInvocationOperation)context.Operation).TargetMethod;
        if (!IsRegistration(method) || method.TypeArguments[method.TypeArguments.Length - 1] is not INamedTypeSymbol { TypeKind: TypeKind.Class } service)
            return;

        if (method.Parameters.Any(parameter => method.TypeArguments.Contains(parameter.Type, SymbolEqualityComparer.Default)))
        {
            registrations.Values.TryAdd(service.OriginalDefinition, true);
            return;
        }

        if (!LAYERS.TryGetValue(LayerOf(service.ContainingAssembly), out string[]? allowed))
            return;

        if (SymbolEqualityComparer.Default.Equals(service.ContainingAssembly, context.Compilation.Assembly))
            registrations.Services.TryAdd(service.OriginalDefinition, true);
        if (method.Name == HOSTED_SERVICE)
            return;

        ITypeSymbol contract = method.TypeArguments[0];
        if (contract.TypeKind == TypeKind.Interface && allowed.Contains(LayerOf(contract.ContainingAssembly)))
            return;

        string layers = string.Join(", ", allowed.Take(allowed.Length - 1)) + (allowed.Length > 1 ? " or " : string.Empty) + allowed[allowed.Length - 1];
        context.ReportDiagnostic(Diagnostic.Create(Descriptors.SERVICE_INTERFACE, context.Operation.Syntax.GetLocation(), service.Name, layers));
    }

    private static void AnalyzeDependencies(CompilationAnalysisContext context, Registrations registrations, INamedTypeSymbol? dbContext)
    {
        foreach (INamedTypeSymbol service in registrations.Services.Keys)
        {
            foreach (IMethodSymbol constructor in service.InstanceConstructors.Where(constructor => !constructor.IsImplicitlyDeclared))
            {
                foreach (IParameterSymbol parameter in constructor.Parameters.Where(parameter => parameter.Locations.Length > 0))
                {
                    bool isValue = parameter.Type is INamedTypeSymbol named && registrations.Values.ContainsKey(named.OriginalDefinition);
                    if (!isValue && IsConcreteClass(parameter.Type, dbContext))
                        context.ReportDiagnostic(Diagnostic.Create(Descriptors.CONCRETE_DEPENDENCY, parameter.Locations[0], parameter.Type.Name, service.Name));
                }
            }
        }
    }

    /// <summary>Whether the method registers a service with the dependency injection container.</summary>
    private static bool IsRegistration(IMethodSymbol method)
    {
        if (!method.IsGenericMethod || method.ContainingNamespace?.ToDisplayString().StartsWith(REGISTRATION_NAMESPACE, StringComparison.Ordinal) != true)
            return false;

        if (method.Name == HOSTED_SERVICE)
            return true;

        string name = method.Name.StartsWith("Try", StringComparison.Ordinal) ? method.Name.Substring("Try".Length) : method.Name;
        name = name.StartsWith("Add", StringComparison.Ordinal) ? name.Substring("Add".Length) : string.Empty;
        name = name.StartsWith("Keyed", StringComparison.Ordinal) ? name.Substring("Keyed".Length) : name;
        return LIFETIMES.Contains(name);
    }

    /// <summary>The assembly's name after its product prefix, such as Server.Apis for Hasana.Server.Apis.</summary>
    private static string LayerOf(IAssemblySymbol? assembly)
    {
        string name = assembly?.Name ?? string.Empty;
        return name.Substring(name.IndexOf('.') + 1);
    }

    /// <summary>Whether a constructor taking the type depends on a concrete class rather than an interface, abstract class, delegate or the database context.</summary>
    private static bool IsConcreteClass(ITypeSymbol type, INamedTypeSymbol? dbContext)
    {
        if (type.TypeKind != TypeKind.Class || type.IsAbstract || type.SpecialType == SpecialType.System_String)
            return false;

        for (INamedTypeSymbol? current = type.BaseType; current is not null && dbContext is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, dbContext))
                return false;
        }

        return true;
    }

    /// <summary>The classes this compilation registers: services by type, and values registered as an instance, such as settings read from configuration.</summary>
    private sealed class Registrations
    {
        public ConcurrentDictionary<INamedTypeSymbol, bool> Services { get; } = new(SymbolEqualityComparer.Default);

        public ConcurrentDictionary<INamedTypeSymbol, bool> Values { get; } = new(SymbolEqualityComparer.Default);
    }
}
