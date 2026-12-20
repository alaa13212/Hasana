using System.Collections.Immutable;
using Hasana.Analyzers.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Hasana.Analyzers;

/// <summary>Reports view records built outside their own file, in production code and Razor components.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ViewFactoryAnalyzer : DiagnosticAnalyzer
{
    private const string VIEW_SUFFIX = "View";
    private const string TEST_SUFFIX = "Tests";
    private const string RAZOR_EXTENSION = ".razor";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.VIEW_BUILT_INLINE);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(Start);
    }

    private static void Start(CompilationStartAnalysisContext context)
    {
        if ((context.Compilation.AssemblyName ?? string.Empty).EndsWith(TEST_SUFFIX, StringComparison.Ordinal))
            return;

        context.RegisterOperationAction(AnalyzeCreation, OperationKind.ObjectCreation);
    }

    private static void AnalyzeCreation(OperationAnalysisContext context)
    {
        IObjectCreationOperation creation = (IObjectCreationOperation)context.Operation;
        if (creation.Type is not INamedTypeSymbol { IsRecord: true } view || !view.Name.EndsWith(VIEW_SUFFIX, StringComparison.Ordinal))
            return;

        SyntaxTree tree = creation.Syntax.SyntaxTree;
        if (IsInside(context.ContainingSymbol, view.OriginalDefinition) || IsDeclaredIn(view, tree) || IsToolWritten(creation.Syntax))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Descriptors.VIEW_BUILT_INLINE, creation.Syntax.GetLocation(), view.Name));
    }

    private static bool IsInside(ISymbol symbol, INamedTypeSymbol view)
    {
        for (INamedTypeSymbol? type = symbol as INamedTypeSymbol ?? symbol.ContainingType; type is not null; type = type.ContainingType)
        {
            if (SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, view))
                return true;
        }

        return false;
    }

    private static bool IsDeclaredIn(INamedTypeSymbol view, SyntaxTree tree) =>
        view.DeclaringSyntaxReferences.Any(reference => reference.SyntaxTree == tree);

    /// <summary>Whether a tool wrote the code, other than the C# a Razor component compiles to.</summary>
    private static bool IsToolWritten(SyntaxNode node) =>
        node.SyntaxTree.IsGenerated()
        && !node.GetLocation().GetMappedLineSpan().Path.EndsWith(RAZOR_EXTENSION, StringComparison.OrdinalIgnoreCase);
}
