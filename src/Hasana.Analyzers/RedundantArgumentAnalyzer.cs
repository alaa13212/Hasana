using System.Collections.Immutable;
using Hasana.Analyzers.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Hasana.Analyzers;

/// <summary>Reports a constant argument that repeats the default of its parameter and may be left out.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RedundantArgumentAnalyzer : DiagnosticAnalyzer
{
    private const string EXPRESSION_TREE = "Expression";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.DEFAULT_ARGUMENT);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeCall, OperationKind.Invocation, OperationKind.ObjectCreation);
    }

    private static void AnalyzeCall(OperationAnalysisContext context)
    {
        (IMethodSymbol? method, ImmutableArray<IArgumentOperation> arguments) = context.Operation switch
        {
            IInvocationOperation call => (call.TargetMethod, call.Arguments),
            IObjectCreationOperation creation => (creation.Constructor, creation.Arguments),
            _ => (null, ImmutableArray<IArgumentOperation>.Empty),
        };
        if (method is null || !arguments.Any(IsRepeatingDefault) || HasOverloads(method) || IsInExpressionTree(context.Operation))
            return;

        foreach (IArgumentOperation argument in arguments)
        {
            if (IsRepeatingDefault(argument) && CanLeaveOut(argument, arguments) && !argument.Syntax.IsWrittenByTool())
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.DEFAULT_ARGUMENT, argument.Syntax.GetLocation(), argument.Parameter!.Name));
        }
    }

    private static bool IsRepeatingDefault(IArgumentOperation argument)
    {
        if (argument.ArgumentKind != ArgumentKind.Explicit || argument.Parameter is not { HasExplicitDefaultValue: true } parameter)
            return false;

        IOperation value = argument.Value;
        while (value is IConversionOperation { IsImplicit: true, ConstantValue.HasValue: false } conversion)
            value = conversion.Operand;

        return value.ConstantValue.HasValue && Equals(value.ConstantValue.Value, parameter.ExplicitDefaultValue);
    }

    /// <summary>Whether no argument written after this one, those a <c>params</c> parameter gathers included, needs it to keep its place.</summary>
    private static bool CanLeaveOut(IArgumentOperation argument, ImmutableArray<IArgumentOperation> arguments) =>
        IsNamed(argument)
        || arguments.All(other =>
            other.ArgumentKind == ArgumentKind.DefaultValue
            || other.ArgumentKind == ArgumentKind.Explicit && other.Syntax.SpanStart <= argument.Syntax.SpanStart
            || IsNamed(other)
            || IsRepeatingDefault(other));

    private static bool IsNamed(IArgumentOperation argument) => argument.Syntax is ArgumentSyntax { NameColon: not null };

    /// <summary>Whether another method of the name could take the call once an argument is left out.</summary>
    private static bool HasOverloads(IMethodSymbol method) =>
        method.MethodKind == MethodKind.Constructor
            ? method.ContainingType.InstanceConstructors.Count(constructor => !constructor.IsImplicitlyDeclared) > 1
            : method.ContainingType.GetMembers(method.Name).Length > 1;

    private static bool IsInExpressionTree(IOperation operation)
    {
        for (IOperation? current = operation; current is not null; current = current.Parent)
        {
            if (current is IAnonymousFunctionOperation && current.Parent?.Type?.Name == EXPRESSION_TREE)
                return true;
        }

        return false;
    }
}
