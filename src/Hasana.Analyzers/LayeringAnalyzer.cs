using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Hasana.Analyzers;

/// <summary>Reports breaches of the Layers rules.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class LayeringAnalyzer : DiagnosticAnalyzer
{
    private const string DOMAIN_SUFFIX = ".Domain";
    private const string INFRASTRUCTURE_SUFFIX = ".Infrastructure";
    private const string DB_CONTEXT = "Microsoft.EntityFrameworkCore.DbContext";
    private const string DB_SET = "Microsoft.EntityFrameworkCore.DbSet`1";
    private const string ENTITY_CONFIGURATION = "Microsoft.EntityFrameworkCore.IEntityTypeConfiguration`1";

    private static readonly string[] IMPLEMENTING_SUFFIXES = [".Infrastructure", ".Server", ".Server.Apis"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Descriptors.ENTITY_LAYER,
        Descriptors.CONFIGURATION_LAYER,
        Descriptors.INTERFACE_LAYER);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(Start);
    }

    private static void Start(CompilationStartAnalysisContext context)
    {
        string assemblyName = context.Compilation.AssemblyName ?? string.Empty;
        INamedTypeSymbol? dbContext = context.Compilation.GetTypeByMetadataName(DB_CONTEXT);
        INamedTypeSymbol? dbSet = context.Compilation.GetTypeByMetadataName(DB_SET);
        INamedTypeSymbol? configuration = context.Compilation.GetTypeByMetadataName(ENTITY_CONFIGURATION);
        bool isDomain = assemblyName.EndsWith(DOMAIN_SUFFIX, StringComparison.Ordinal);
        bool isInfrastructure = assemblyName.EndsWith(INFRASTRUCTURE_SUFFIX, StringComparison.Ordinal);
        bool isImplementing = IMPLEMENTING_SUFFIXES.Any(suffix => assemblyName.EndsWith(suffix, StringComparison.Ordinal));
        context.RegisterSymbolAction(
            symbolContext => AnalyzeType(symbolContext, new LayerTypes(dbContext, dbSet, configuration), new Layer(isDomain, isInfrastructure, isImplementing)),
            SymbolKind.NamedType);
    }

    private static void AnalyzeType(SymbolAnalysisContext context, LayerTypes types, Layer layer)
    {
        INamedTypeSymbol type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind == TypeKind.Interface && layer.IsImplementing)
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.INTERFACE_LAYER, type.Locations[0], type.Name));

        bool isConfiguration = types.Configuration is not null
            && type.AllInterfaces.Any(contract => SymbolEqualityComparer.Default.Equals(contract.OriginalDefinition, types.Configuration));
        if (isConfiguration && !layer.IsInfrastructure)
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.CONFIGURATION_LAYER, type.Locations[0], type.Name));

        if (layer.IsDomain || types.DbContext is null || types.DbSet is null || !DerivesFrom(type, types.DbContext))
            return;

        foreach (IPropertySymbol property in type.GetMembers().OfType<IPropertySymbol>())
        {
            if (property.Type is not INamedTypeSymbol { IsGenericType: true } set || !SymbolEqualityComparer.Default.Equals(set.OriginalDefinition, types.DbSet))
                continue;

            ITypeSymbol entity = set.TypeArguments[0];
            if (SymbolEqualityComparer.Default.Equals(entity.ContainingAssembly, context.Compilation.Assembly))
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.ENTITY_LAYER, property.Locations[0], entity.Name));
        }
    }

    private static bool DerivesFrom(INamedTypeSymbol type, INamedTypeSymbol baseType)
    {
        for (INamedTypeSymbol? current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, baseType))
                return true;
        }

        return false;
    }

    /// <summary>The EF Core types the layer rules look for; null when the compilation does not reference them.</summary>
    private readonly struct LayerTypes(INamedTypeSymbol? dbContext, INamedTypeSymbol? dbSet, INamedTypeSymbol? configuration)
    {
        public INamedTypeSymbol? DbContext { get; } = dbContext;

        public INamedTypeSymbol? DbSet { get; } = dbSet;

        public INamedTypeSymbol? Configuration { get; } = configuration;
    }

    /// <summary>Which layer the compiled project is.</summary>
    private readonly struct Layer(bool isDomain, bool isInfrastructure, bool isImplementing)
    {
        public bool IsDomain { get; } = isDomain;

        public bool IsInfrastructure { get; } = isInfrastructure;

        /// <summary>Whether the project implements interfaces lower layers declare.</summary>
        public bool IsImplementing { get; } = isImplementing;
    }
}
