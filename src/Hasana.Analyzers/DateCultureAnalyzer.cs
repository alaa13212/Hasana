using System.Collections.Immutable;
using Hasana.Analyzers.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Hasana.Analyzers;

/// <summary>Reports a date or time that is written or read without saying in which culture.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DateCultureAnalyzer : DiagnosticAnalyzer
{
    private const string SYSTEM = "System";

    private static readonly string[] DATE_TYPES = [nameof(DateTime), nameof(DateTimeOffset), "DateOnly", "TimeOnly"];
    private static readonly string[] CULTURE_METHODS = ["ToString", "Parse", "ParseExact", "TryParse", "TryParseExact"];

    /// <summary>The formats that every culture writes alike.</summary>
    private static readonly string[] INVARIANT_FORMATS = ["O", "o", "R", "r", "s", "u"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.DATE_CULTURE);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeCall, OperationKind.Invocation);
    }

    private static void AnalyzeCall(OperationAnalysisContext context)
    {
        IInvocationOperation call = (IInvocationOperation)context.Operation;
        IMethodSymbol method = call.TargetMethod;
        if (!CULTURE_METHODS.Contains(method.Name) || !DATE_TYPES.Contains(method.ContainingType.Name) || method.ContainingNamespace.Name != SYSTEM)
            return;

        if (call.Arguments.Any(IsCultureOrInvariantFormat) || call.Syntax.IsWrittenByTool())
            return;

        context.ReportDiagnostic(Diagnostic.Create(Descriptors.DATE_CULTURE, call.Syntax.GetLocation(), method.ContainingType.Name, method.Name));
    }

    private static bool IsCultureOrInvariantFormat(IArgumentOperation argument) =>
        argument.ArgumentKind == ArgumentKind.Explicit && argument.Parameter?.Type.Name == nameof(IFormatProvider)
        || argument.Value.ConstantValue is { HasValue: true, Value: string format } && INVARIANT_FORMATS.Contains(format);
}
