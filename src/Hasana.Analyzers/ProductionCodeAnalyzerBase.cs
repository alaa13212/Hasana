using Microsoft.CodeAnalysis.Diagnostics;

namespace Hasana.Analyzers;

/// <summary>An analyzer of the operations in production code, the C# of Razor components included.</summary>
public abstract class ProductionCodeAnalyzerBase : DiagnosticAnalyzer
{
    private const string TEST_SUFFIX = "Tests";

    public sealed override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (!(start.Compilation.AssemblyName ?? string.Empty).EndsWith(TEST_SUFFIX, StringComparison.Ordinal))
                Register(start);
        });
    }

    /// <summary>Registers what the analyzer looks at in a compilation that is not a test project.</summary>
    protected abstract void Register(CompilationStartAnalysisContext context);
}
