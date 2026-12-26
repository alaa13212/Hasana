using System.Collections.Immutable;
using Hasana.Analyzers.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Hasana.Analyzers;

/// <summary>Reports a local or parameter that hides one around it, and a member of a nested type that hides a static member of the type around it.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HiddenNameAnalyzer : DiagnosticAnalyzer
{
    private const string OUTER_LOCAL = "an outer local or parameter";
    private const string PRIMARY_PARAMETER = "a primary constructor parameter";
    private const string OUTER_MEMBER = "a static member of the outer type";
    private const string DISCARD = "_";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.HIDDEN_NAME);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(
            AnalyzeMember,
            SyntaxKind.MethodDeclaration,
            SyntaxKind.ConstructorDeclaration,
            SyntaxKind.OperatorDeclaration,
            SyntaxKind.ConversionOperatorDeclaration,
            SyntaxKind.PropertyDeclaration,
            SyntaxKind.IndexerDeclaration,
            SyntaxKind.FieldDeclaration);
        context.RegisterSymbolAction(AnalyzeNestedType, SymbolKind.NamedType);
    }

    private static void AnalyzeMember(SyntaxNodeAnalysisContext context)
    {
        MemberDeclarationSyntax member = (MemberDeclarationSyntax)context.Node;
        ParameterListSyntax? primary = member is ConstructorDeclarationSyntax || member.Modifiers.Any(SyntaxKind.StaticKeyword) ? null : (member.Parent as TypeDeclarationSyntax)?.ParameterList;
        Dictionary<string, List<SyntaxToken>> declared = new();
        foreach (SyntaxNode node in member.DescendantNodes())
        {
            SyntaxToken name = NameOf(node);
            if (name.ValueText is "" or DISCARD || name.Parent?.Parent?.Parent == member && member is FieldDeclarationSyntax)
                continue;

            if (!declared.TryGetValue(name.ValueText, out List<SyntaxToken>? earlier))
                declared[name.ValueText] = earlier = new List<SyntaxToken>();

            string? hidden = null;
            if (earlier.Any(outer => IsInScope(outer, name)))
                hidden = OUTER_LOCAL;
            else if (primary?.Parameters.FirstOrDefault(parameter => parameter.Identifier.ValueText == name.ValueText) is { } captured && IsCaptured(captured, context))
                hidden = PRIMARY_PARAMETER;

            earlier.Add(name);
            if (hidden is not null && !node.IsWrittenByTool())
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.HIDDEN_NAME, name.GetLocation(), name.ValueText, hidden));
        }
    }

    /// <summary>Whether the local or parameter <paramref name="outer" /> names, declared earlier, may be used where <paramref name="inner" /> stands.</summary>
    private static bool IsInScope(SyntaxToken outer, SyntaxToken inner)
    {
        SyntaxNode declaration = outer.Parent!;
        if (declaration is not ParameterSyntax and not ForEachStatementSyntax && declaration.Span.Contains(inner.Span))
            return false;

        SyntaxNode? scope = declaration is ForEachStatementSyntax ? declaration : declaration.Parent;
        while (scope is not null && !IsScope(scope))
            scope = scope.Parent;

        return scope is not null && scope.Span.Contains(inner.Span) && !(scope is CommonForEachStatementSyntax loop && loop.Expression.Span.Contains(inner.Span));
    }

    private static bool IsScope(SyntaxNode node) =>
        node is BlockSyntax or SwitchSectionSyntax or SwitchExpressionArmSyntax or ForStatementSyntax or CommonForEachStatementSyntax or WhileStatementSyntax or UsingStatementSyntax
            or LockStatementSyntax or FixedStatementSyntax or CatchClauseSyntax or QueryClauseSyntax or AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or ArrowExpressionClauseSyntax
            or MemberDeclarationSyntax;

    /// <summary>Whether a member of the type reads <paramref name="parameter" />, other than to set a field or property at its start.</summary>
    private static bool IsCaptured(ParameterSyntax parameter, SyntaxNodeAnalysisContext context)
    {
        IParameterSymbol? symbol = context.SemanticModel.GetDeclaredSymbol(parameter, context.CancellationToken);
        return ((TypeDeclarationSyntax)parameter.Parent!.Parent!).Members.Where(member => member is not FieldDeclarationSyntax)
            .SelectMany(member => member.DescendantNodes(node => node is not (EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax } or TypeDeclarationSyntax)))
            .OfType<IdentifierNameSyntax>()
            .Any(name => name.Identifier.ValueText == parameter.Identifier.ValueText && SymbolEqualityComparer.Default.Equals(context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol, symbol));
    }

    private static void AnalyzeNestedType(SymbolAnalysisContext context)
    {
        INamedTypeSymbol type = (INamedTypeSymbol)context.Symbol;
        if (type.ContainingType is null || type.TypeKind == TypeKind.Enum || !type.CanBeReferencedByName)
            return;

        foreach (ISymbol member in type.GetMembers())
        {
            if (member.IsImplicitlyDeclared && member is not IPropertySymbol || !member.CanBeReferencedByName || member.IsInherited())
                continue;

            if (HasStatic(type.ContainingType, member) && !member.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax(context.CancellationToken).IsWrittenByTool()))
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.HIDDEN_NAME, member.Locations[0], member.Name, OUTER_MEMBER));
        }
    }

    /// <summary>Whether a type around <paramref name="outer" />, itself included, has a static member of the member's name; methods do not hide methods.</summary>
    private static bool HasStatic(INamedTypeSymbol outer, ISymbol member)
    {
        for (INamedTypeSymbol? type = outer; type is not null; type = type.ContainingType)
        {
            if (type.GetMembers(member.Name).Any(other => other.IsStatic && other is not INamedTypeSymbol && !(other is IMethodSymbol && member is IMethodSymbol)))
                return true;
        }

        return false;
    }

    private static SyntaxToken NameOf(SyntaxNode node) => node switch
    {
        VariableDeclaratorSyntax variable => variable.Identifier,
        SingleVariableDesignationSyntax designation => designation.Identifier,
        ParameterSyntax parameter => parameter.Identifier,
        ForEachStatementSyntax loop => loop.Identifier,
        _ => default,
    };
}
