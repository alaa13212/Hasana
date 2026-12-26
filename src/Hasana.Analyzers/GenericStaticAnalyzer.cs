using System.Collections.Immutable;
using Hasana.Analyzers.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Hasana.Analyzers;

/// <summary>Reports a static field of a generic type whose own type names none of the type parameters.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class GenericStaticAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.STATIC_IN_GENERIC);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeField, SymbolKind.Field);
    }

    private static void AnalyzeField(SymbolAnalysisContext context)
    {
        IFieldSymbol field = (IFieldSymbol)context.Symbol;
        if (!field.IsStatic || field.IsConst || field.IsImplicitlyDeclared || !field.ContainingType.IsGenericType || NamesTypeParameter(field.Type))
            return;

        if (field.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax(context.CancellationToken).IsWrittenByTool()))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Descriptors.STATIC_IN_GENERIC, field.Locations[0], field.Name));
    }

    private static bool NamesTypeParameter(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => true,
        IArrayTypeSymbol array => NamesTypeParameter(array.ElementType),
        INamedTypeSymbol named => named.TypeArguments.Any(NamesTypeParameter) || named.ContainingType is { } outer && NamesTypeParameter(outer),
        _ => false,
    };
}
