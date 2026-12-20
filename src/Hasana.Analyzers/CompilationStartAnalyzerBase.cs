using Microsoft.CodeAnalysis.Diagnostics;

namespace Hasana.Analyzers;

/// <summary>An analyzer that skips generated code, runs concurrently and starts its work once per compilation.</summary>
public abstract class CompilationStartAnalyzerBase : DiagnosticAnalyzer
{
    public sealed override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(Start);
    }

    /// <summary>Registers the analyzer's actions for the compilation <paramref name="context" /> starts.</summary>
    protected abstract void Start(CompilationStartAnalysisContext context);
}
