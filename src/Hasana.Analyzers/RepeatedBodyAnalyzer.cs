using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text;
using Hasana.Analyzers.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Hasana.Analyzers;

/// <summary>Reports methods that repeat one body for different parameter types, which the Generics rule makes one generic method.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RepeatedBodyAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.REPEATED_BODY);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(Start);
    }

    private static void Start(CompilationStartAnalysisContext context)
    {
        ConcurrentBag<Shape> shapes = new();
        context.RegisterSymbolAction(symbolContext => Collect(symbolContext, shapes), SymbolKind.Method);
        context.RegisterCompilationEndAction(endContext => Report(endContext, shapes));
    }

    private static void Collect(SymbolAnalysisContext context, ConcurrentBag<Shape> shapes)
    {
        IMethodSymbol method = (IMethodSymbol)context.Symbol;
        if (method.MethodKind != MethodKind.Ordinary || method.Parameters.Length == 0 || method.IsGenericMethod || method.IsInherited())
            return;

        if (method.DeclaringSyntaxReferences.Length != 1)
            return;

        SyntaxNode syntax = method.DeclaringSyntaxReferences[0].GetSyntax(context.CancellationToken);
        if (syntax.SyntaxTree.IsGenerated() || syntax is not MethodDeclarationSyntax declaration)
            return;

        SyntaxNode? body = (SyntaxNode?)declaration.Body ?? declaration.ExpressionBody;
        if (body is null)
            return;

        shapes.Add(new Shape(method, Tokens(body)));
    }

    private static void Report(CompilationAnalysisContext context, ConcurrentBag<Shape> shapes)
    {
        IEnumerable<IGrouping<string, Shape>> groups = shapes.GroupBy(shape => $"{shape.Method.Name}/{shape.Method.Parameters.Length}/{shape.Body}");
        foreach (IGrouping<string, Shape> group in groups)
        {
            Shape[] repeats = group.ToArray();
            string[] signatures = repeats.Select(shape => string.Join(", ", shape.Method.Parameters.Select(parameter => parameter.Type.ToDisplayString()))).Distinct().ToArray();
            if (signatures.Length < 2)
                continue;

            string types = string.Join(" and ", signatures.Select(signature => $"({signature})"));
            foreach (Shape repeat in repeats)
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.REPEATED_BODY, repeat.Method.Locations[0], repeat.Method.Name, types));
        }
    }

    /// <summary>The body's tokens without spacing or comments.</summary>
    private static string Tokens(SyntaxNode body)
    {
        StringBuilder text = new();
        foreach (SyntaxToken token in body.DescendantTokens())
            text.Append(token.Text).Append(' ');

        return text.ToString();
    }

    /// <summary>A method and the tokens of its body.</summary>
    private sealed class Shape(IMethodSymbol method, string body)
    {
        public IMethodSymbol Method { get; } = method;

        public string Body { get; } = body;
    }
}
