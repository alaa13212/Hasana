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
    private const string FORMATTABLE = "IFormattable";

    /// <summary>The types that write a date: the calendar it is read by and what writes a moment in the browser's time zone.</summary>
    private static readonly string[] DATE_WRITERS = ["WorkingCalendar", "IFormatter"];

    private static readonly string[] ISOLATING_METHODS = ["Isolated", "ListOf"];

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
    ///     another type than <paramref name="writer" /> and <see cref="string" /> makes of numbers, dates and enum values alone.
    /// </summary>
    private static bool IsPlainText(IOperation value, INamedTypeSymbol writer)
    {
        if (value.Type?.SpecialType != SpecialType.System_String || value.ConstantValue.HasValue)
            return false;

        return value switch
        {
            IConditionalOperation { WhenTrue: var chosen, WhenFalse: { } other } => IsPlainText(Unconverted(chosen), writer) || IsPlainText(Unconverted(other), writer),
            ICoalesceOperation { Value: var first, WhenNull: var fallback } => IsPlainText(Unconverted(first), writer) || IsPlainText(Unconverted(fallback), writer),
            IInvocationOperation call => IsPlainTextFrom(call, writer),
            IPropertyReferenceOperation { Property.ContainingType.Name: LOCALIZED } => false,
            _ => true,
        };
    }

    /// <summary>Whether the text <paramref name="call" /> answers may be text a person typed, as <see cref="IsPlainText" /> tells it.</summary>
    private static bool IsPlainTextFrom(IInvocationOperation call, INamedTypeSymbol writer)
    {
        IMethodSymbol method = call.TargetMethod;
        if (ISOLATING_METHODS.Contains(method.Name))
            return false;

        if (method.MethodKind == MethodKind.DelegateInvoke || method.ContainingType.SpecialType == SpecialType.System_String || SymbolEqualityComparer.Default.Equals(method.OutermostType(), writer))
            return true;

        return call.Arguments.Where(argument => argument.ArgumentKind == ArgumentKind.Explicit).Select(argument => argument.Value).Append(call.Instance)
            .Any(source => source is not null && !IsWithoutNames(Unconverted(source)));
    }

    /// <summary>Whether <paramref name="source" /> holds no text a person typed: a number, a date, an enum value, a constant, a culture, a localizer or what writes dates.</summary>
    private static bool IsWithoutNames(IOperation source) =>
        source.ConstantValue.HasValue
        || IsLocalizer(source.Type)
        || source.Type is { SpecialType: not SpecialType.System_String } type
        && (type.IsBoolean() || DATE_WRITERS.Contains(type.Name) || type.AllInterfaces.Any(contract => contract.Name is FORMATTABLE or nameof(IFormatProvider)));

    private static IOperation Unconverted(IOperation value) => value is IConversionOperation conversion ? conversion.Operand : value;
}
