using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Hasana.Analyzers;

/// <summary>Reports a client test that starts a click, or another event of a page, on an element it waited for or while it waits, without awaiting the event, or that drops the task of an event or of a helper that takes a page.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PageEventAnalyzer : CompilationStartAnalyzerBase
{
    private const string LIBRARY = "Bunit";
    private const string ASYNC_SUFFIX = "Async";
    private const string WAIT_PREFIX = "WaitFor";
    private const string PAGE_TYPE = "IRenderedComponent";
    private const string TASK_TYPE = "Task";

    private static readonly string[] EVENT_TYPES = ["EventHandlerDispatchExtensions", "TriggerEventDispatchExtensions"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.EVENT_NOT_AWAITED);

    protected override void Start(CompilationStartAnalysisContext context) => context.RegisterOperationAction(AnalyzeCall, OperationKind.Invocation);

    private static void AnalyzeCall(OperationAnalysisContext context)
    {
        IInvocationOperation call = (IInvocationOperation)context.Operation;
        string? instead = IsPageEvent(call.TargetMethod) ? InsteadOfEvent(call) : InsteadOfHelper(call);
        if (instead is not null)
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.EVENT_NOT_AWAITED, call.Syntax.GetLocation(), instead));
    }

    /// <summary>What to write instead of the event, or null when it may stay.</summary>
    private static string? InsteadOfEvent(IInvocationOperation call)
    {
        string name = call.TargetMethod.Name;
        if (name.EndsWith(ASYNC_SUFFIX, StringComparison.Ordinal))
            return UseOf(call) is IExpressionStatementOperation or ISimpleAssignmentOperation { Target: IDiscardOperation } ? $"await element.{name}()" : null;

        if (IsInsideWait(call))
            return $"await page.WaitForElement(\"…\").{name}{ASYNC_SUFFIX}()";

        return IsWaitedFor(SourceOf(call)) ? $"await element.{name}{ASYNC_SUFFIX}()" : null;
    }

    /// <summary>What to write instead of the call of a helper of our own that takes a page, or null when its task is not dropped by a statement.</summary>
    private static string? InsteadOfHelper(IInvocationOperation call)
    {
        IMethodSymbol method = call.TargetMethod;
        if (method.ReturnType.Name != TASK_TYPE || method.DeclaringSyntaxReferences.IsEmpty || UseOf(call) is not IExpressionStatementOperation)
            return null;

        bool isOnPage = IsPage(call.Instance?.Type) || method.IsExtensionMethod && IsPage(method.Parameters[0].Type);
        if (isOnPage)
            return $"await page.{method.Name}(…)";

        return method.Parameters.Any(parameter => IsPage(parameter.Type)) ? $"await {method.Name}(…)" : null;
    }

    private static bool IsPageEvent(IMethodSymbol method) => EVENT_TYPES.Contains(method.ContainingType.Name) && IsOfLibrary(method);

    private static bool IsPage(ITypeSymbol? type) => type?.Name == PAGE_TYPE;

    /// <summary>What uses the value of the call, past the <c>?.</c> that leads to it.</summary>
    private static IOperation? UseOf(IInvocationOperation call)
    {
        IOperation? use = call.Parent;
        while (use is IConditionalAccessOperation or IConversionOperation)
            use = use.Parent;

        return use;
    }

    /// <summary>Whether the call runs in a lambda that a wait, bUnit's or our own, repeats until the page is as the test expects.</summary>
    private static bool IsInsideWait(IInvocationOperation call)
    {
        for (IOperation? outer = call.Parent; outer is not null; outer = outer.Parent)
        {
            if (outer is IInvocationOperation wait && IsWait(wait.TargetMethod))
                return true;
        }

        return false;
    }

    private static bool IsWait(IMethodSymbol method) => method.Name.StartsWith(WAIT_PREFIX, StringComparison.Ordinal);

    /// <summary>Whether the value was read from what a call that waits for the page returned.</summary>
    private static bool IsWaitedFor(IOperation? value)
    {
        while (value is not null)
        {
            if (value is IInvocationOperation wait && IsWait(wait.TargetMethod))
                return true;

            value = SourceOf(value);
        }

        return false;
    }

    /// <summary>What the value was read from: the object a member belongs to, the first argument of an extension method, what is awaited, or what a local starts as.</summary>
    private static IOperation? SourceOf(IOperation value) => value switch
    {
        IInvocationOperation { Instance: { } instance } => instance,
        IInvocationOperation { TargetMethod.IsExtensionMethod: true } call => call.Arguments.First(argument => argument.Parameter?.Ordinal == 0).Value,
        IPropertyReferenceOperation property => property.Instance,
        IConversionOperation conversion => conversion.Operand,
        IAwaitOperation wait => wait.Operation,
        IConditionalAccessOperation access => access.WhenNotNull,
        IConditionalAccessInstanceOperation instance => CheckedValueOf(instance),
        ILocalReferenceOperation local when !IsPage(local.Local.Type) => StartOf(local),
        _ => null,
    };

    /// <summary>What stands before the <c>?.</c> that the instance belongs to.</summary>
    private static IOperation? CheckedValueOf(IConditionalAccessInstanceOperation instance)
    {
        IOperation part = instance;
        while (part.Parent is { } parent)
        {
            if (parent is IConditionalAccessOperation access && access.WhenNotNull == part)
                return access.Operation;

            part = parent;
        }

        return null;
    }

    /// <summary>What a local is declared with, or the collection a loop reads it from. A local used before its start ends, as in code still being typed, has none, so that following locals always ends.</summary>
    private static IOperation? StartOf(ILocalReferenceOperation local)
    {
        if (local.Local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not { } declaration)
            return null;

        IOperation? start = local.SemanticModel?.GetOperation(declaration) switch
        {
            IVariableDeclaratorOperation declarator => declarator.GetVariableInitializer()?.Value,
            IForEachLoopOperation loop => loop.Collection,
            _ => null,
        };
        return start?.Syntax.Span.End <= local.Syntax.SpanStart ? start : null;
    }

    private static bool IsOfLibrary(IMethodSymbol method) => method.ContainingNamespace is { Name: LIBRARY, ContainingNamespace.IsGlobalNamespace: true };
}
