using System.Collections.Immutable;
using Hasana.Analyzers.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Hasana.Analyzers;

/// <summary>Reports view, row and summary records built or copied with <c>with</c> outside their own file, in production code and Razor components.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ResultRecordFactoryAnalyzer : DiagnosticAnalyzer
{
    private const string TEST_SUFFIX = "Tests";
    private const string RAZOR_EXTENSION = ".razor";
    private static readonly string[] RESULT_SUFFIXES = ["View", "Row", "Summary"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.RESULT_BUILT_INLINE);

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

        context.RegisterOperationAction(AnalyzeBuild, OperationKind.ObjectCreation, OperationKind.With);
    }

    /// <summary>Reports a <c>new</c> or a <c>with</c> that makes a result record outside its own file.</summary>
    private static void AnalyzeBuild(OperationAnalysisContext context)
    {
        IOperation build = context.Operation;
        if (build.Type is not INamedTypeSymbol { IsRecord: true } result || !IsResultName(result.Name))
            return;

        if (IsInside(context.ContainingSymbol, result.OriginalDefinition) || IsDeclaredIn(result.OriginalDefinition, build.Syntax.SyntaxTree) || IsToolWritten(build.Syntax))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Descriptors.RESULT_BUILT_INLINE, build.Syntax.GetLocation(), result.Name));
    }

    private static bool IsResultName(string name) =>
        RESULT_SUFFIXES.Any(suffix => name.EndsWith(suffix, StringComparison.Ordinal));

    private static bool IsInside(ISymbol symbol, INamedTypeSymbol result)
    {
        for (INamedTypeSymbol? type = symbol as INamedTypeSymbol ?? symbol.ContainingType; type is not null; type = type.ContainingType)
        {
            if (SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, result))
                return true;
        }

        return false;
    }

    private static bool IsDeclaredIn(INamedTypeSymbol result, SyntaxTree tree) =>
        result.DeclaringSyntaxReferences.Any(reference => reference.SyntaxTree == tree);

    /// <summary>Whether a tool wrote the code, other than the C# a Razor component compiles to.</summary>
    private static bool IsToolWritten(SyntaxNode node) =>
        node.SyntaxTree.IsGenerated()
        && !node.GetLocation().GetMappedLineSpan().Path.EndsWith(RAZOR_EXTENSION, StringComparison.OrdinalIgnoreCase);
}
