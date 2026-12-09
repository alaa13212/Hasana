using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Hasana.Analyzers;

/// <summary>Reports static events and event subscriptions made with anonymous functions.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EventAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Descriptors.STATIC_EVENT, Descriptors.ANONYMOUS_HANDLER);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeEvent, SymbolKind.Event);
        context.RegisterSyntaxNodeAction(AnalyzeSubscription, SyntaxKind.AddAssignmentExpression);
    }

    private static void AnalyzeEvent(SymbolAnalysisContext context)
    {
        if (!context.Symbol.IsStatic)
            return;

        context.ReportDiagnostic(Diagnostic.Create(Descriptors.STATIC_EVENT, context.Symbol.Locations[0], context.Symbol.Name));
    }

    private static void AnalyzeSubscription(SyntaxNodeAnalysisContext context)
    {
        AssignmentExpressionSyntax assignment = (AssignmentExpressionSyntax)context.Node;
        if (assignment.Right is not AnonymousFunctionExpressionSyntax)
            return;

        if (context.SemanticModel.GetSymbolInfo(assignment.Left, context.CancellationToken).Symbol is not IEventSymbol subscribed)
            return;

        context.ReportDiagnostic(Diagnostic.Create(Descriptors.ANONYMOUS_HANDLER, assignment.GetLocation(), subscribed.Name));
    }
}
