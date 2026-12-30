using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Hasana.Analyzers;

/// <summary>Reports a client test that starts a click, or another event of a page, on an element it waited for without awaiting the event, or that drops the task of one.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PageEventAnalyzer : CompilationStartAnalyzerBase
{
    private const string LIBRARY = "Bunit";
    private const string ASYNC_SUFFIX = "Async";
    private const string WAIT_PREFIX = "WaitFor";
    private const string PAGE_TYPE = "IRenderedComponent";

    private static readonly string[] EVENT_TYPES = ["EventHandlerDispatchExtensions", "TriggerEventDispatchExtensions"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.EVENT_NOT_AWAITED);

    protected override void Start(CompilationStartAnalysisContext context) => context.RegisterOperationAction(AnalyzeCall, OperationKind.Invocation);

    private static void AnalyzeCall(OperationAnalysisContext context)
    {
        IInvocationOperation call = (IInvocationOperation)context.Operation;
        IMethodSymbol method = call.TargetMethod;
        if (!EVENT_TYPES.Contains(method.ContainingType.Name) || !IsOfLibrary(method))
            return;

        bool isTask = method.Name.EndsWith(ASYNC_SUFFIX, StringComparison.Ordinal);
        if (isTask ? !IsDropped(call) : !IsWaitedFor(SourceOf(call)))
            return;

        string name = isTask ? method.Name : method.Name + ASYNC_SUFFIX;
        context.ReportDiagnostic(Diagnostic.Create(Descriptors.EVENT_NOT_AWAITED, call.Syntax.GetLocation(), name));
    }

    private static bool IsDropped(IInvocationOperation call) =>
        call.Parent is IExpressionStatementOperation or ISimpleAssignmentOperation { Target: IDiscardOperation };

    /// <summary>Whether the value was read from what a call that waits for the page returned.</summary>
    private static bool IsWaitedFor(IOperation? value)
    {
        while (value is not null)
        {
            if (value is IInvocationOperation wait && wait.TargetMethod.Name.StartsWith(WAIT_PREFIX, StringComparison.Ordinal))
                return true;

            value = SourceOf(value);
        }

        return false;
    }

    /// <summary>What the value was read from: the object a member belongs to, the first argument of an extension method, or what a local starts as.</summary>
    private static IOperation? SourceOf(IOperation value) => value switch
    {
        IInvocationOperation { Instance: { } instance } => instance,
        IInvocationOperation { TargetMethod.IsExtensionMethod: true } call => call.Arguments.First(argument => argument.Parameter?.Ordinal == 0).Value,
        IPropertyReferenceOperation property => property.Instance,
        IConversionOperation conversion => conversion.Operand,
        ILocalReferenceOperation local when local.Local.Type.Name != PAGE_TYPE => StartOf(local),
        _ => null,
    };

    private static IOperation? StartOf(ILocalReferenceOperation local) =>
        local.Local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is { } declaration
        && local.SemanticModel?.GetOperation(declaration) is IVariableDeclaratorOperation declarator
            ? declarator.GetVariableInitializer()?.Value
            : null;

    private static bool IsOfLibrary(IMethodSymbol method) => method.ContainingNamespace is { Name: LIBRARY, ContainingNamespace.IsGlobalNamespace: true };
}
