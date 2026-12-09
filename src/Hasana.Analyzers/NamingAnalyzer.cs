using System.Collections.Immutable;
using Hasana.Analyzers.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Hasana.Analyzers;

/// <summary>Reports Boolean names without a question prefix and abstract classes without the Base suffix.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NamingAnalyzer : DiagnosticAnalyzer
{
    private const string ABSTRACT_SUFFIX = "Base";
    private const string DISCARD = "_";

    private static readonly string[] BOOLEAN_PREFIXES = ["is", "has", "can", "should", "did"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Descriptors.BOOLEAN_NAME, Descriptors.ABSTRACT_NAME);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeAbstractClass, SymbolKind.NamedType);
        context.RegisterSyntaxNodeAction(
            AnalyzeBooleanName,
            SyntaxKind.VariableDeclarator,
            SyntaxKind.PropertyDeclaration,
            SyntaxKind.Parameter,
            SyntaxKind.SingleVariableDesignation,
            SyntaxKind.ForEachStatement);
    }

    private static void AnalyzeAbstractClass(SymbolAnalysisContext context)
    {
        INamedTypeSymbol type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind != TypeKind.Class || !type.IsAbstract || type.IsStatic || type.Name.EndsWith(ABSTRACT_SUFFIX, StringComparison.Ordinal))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Descriptors.ABSTRACT_NAME, type.Locations[0], type.Name));
    }

    private static void AnalyzeBooleanName(SyntaxNodeAnalysisContext context)
    {
        if (context.Node is ParameterSyntax { Parent.Parent: AnonymousFunctionExpressionSyntax } or ParameterSyntax { Parent: not ParameterListSyntax })
            return;

        ISymbol? symbol = context.SemanticModel.GetDeclaredSymbol(context.Node, context.CancellationToken);
        if (symbol is null || symbol.Name == DISCARD || !Type(symbol).IsBoolean() || HasQuestionPrefix(symbol.Name))
            return;

        ISymbol owner = symbol is IParameterSymbol parameter ? parameter.ContainingSymbol : symbol;
        if (owner.IsInherited() || owner is IMethodSymbol { MethodKind: MethodKind.DelegateInvoke or MethodKind.LambdaMethod })
            return;

        context.ReportDiagnostic(Diagnostic.Create(Descriptors.BOOLEAN_NAME, symbol.Locations[0], symbol.Name));
    }

    private static ITypeSymbol? Type(ISymbol symbol) => symbol switch
    {
        IFieldSymbol field => field.Type,
        IPropertySymbol property => property.Type,
        IParameterSymbol parameter => parameter.Type,
        ILocalSymbol local => local.Type,
        _ => null,
    };

    private static bool HasQuestionPrefix(string name)
    {
        string bare = name.TrimStart('_', '@');
        foreach (string prefix in BOOLEAN_PREFIXES)
        {
            if (bare.Length > prefix.Length
                && bare.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && (char.IsUpper(bare[prefix.Length]) || bare[prefix.Length] == '_'))
                return true;
        }

        return false;
    }
}
