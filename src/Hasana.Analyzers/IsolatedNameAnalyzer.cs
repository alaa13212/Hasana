using System.Collections.Immutable;
using Hasana.Analyzers.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Hasana.Analyzers;

/// <summary>Reports text that is set into interface words without isolating it, in production code and Razor components.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class IsolatedNameAnalyzer : ProductionCodeAnalyzerBase
{
    private const string LOCALIZER = "IStringLocalizer";
    private const string LOCALIZED = "LocalizedString";
    private const string ISOLATE = "Isolated";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.NAME_NOT_ISOLATED);

    protected override void Register(CompilationStartAnalysisContext context) =>
        context.RegisterOperationAction(AnalyzeWords, OperationKind.PropertyReference);

    /// <summary>Reports each plain text among the arguments of a localizer's words.</summary>
    private static void AnalyzeWords(OperationAnalysisContext context)
    {
        IPropertyReferenceOperation words = (IPropertyReferenceOperation)context.Operation;
        if (!words.Property.IsIndexer || !IsLocalizer(words.Instance?.Type) || words.Syntax.IsWrittenByTool())
            return;

        foreach (IOperation argument in words.Arguments.Skip(1).SelectMany(argument => Elements(argument.Value)))
        {
            if (IsPlainText(argument, context.ContainingSymbol.OutermostType()))
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.NAME_NOT_ISOLATED, argument.Syntax.GetLocation(), argument.Syntax.ToString()));
        }
    }

    private static bool IsLocalizer(ITypeSymbol? type) =>
        type is not null && (type.Name == LOCALIZER || type.AllInterfaces.Any(contract => contract.Name == LOCALIZER));

    private static IEnumerable<IOperation> Elements(IOperation value) =>
        Unconverted(value) is IArrayCreationOperation { Initializer: { } list } ? list.ElementValues.Select(Unconverted) : Enumerable.Empty<IOperation>();

    /// <summary>
    ///     Whether <paramref name="value" /> may be text a person typed: any text but a constant, interface words, isolated text and what a method of
    ///     another type than <paramref name="writer" /> and <see cref="string" /> writes, such as a date.
    /// </summary>
    private static bool IsPlainText(IOperation value, INamedTypeSymbol writer)
    {
        if (value.Type?.SpecialType != SpecialType.System_String || value.ConstantValue.HasValue)
            return false;

        return value switch
        {
            IConditionalOperation { WhenTrue: var chosen, WhenFalse: { } other } => IsPlainText(Unconverted(chosen), writer) || IsPlainText(Unconverted(other), writer),
            ICoalesceOperation { Value: var first, WhenNull: var fallback } => IsPlainText(Unconverted(first), writer) || IsPlainText(Unconverted(fallback), writer),
            IInvocationOperation { TargetMethod: var method } => method.Name != ISOLATE
                && (method.ContainingType.SpecialType == SpecialType.System_String || SymbolEqualityComparer.Default.Equals(method.OutermostType(), writer)),
            IPropertyReferenceOperation { Property.ContainingType.Name: LOCALIZED } => false,
            _ => true,
        };
    }

    private static IOperation Unconverted(IOperation value) => value is IConversionOperation conversion ? conversion.Operand : value;
}
