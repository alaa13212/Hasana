using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Hasana.Analyzers;

/// <summary>Reports comments on statements, long comments and ponytail comments.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CommentAnalyzer : DiagnosticAnalyzer
{
    private const int MAX_LINES = 3;
    private const string PONYTAIL_MARKER = "ponytail:";

    private static readonly Regex MARKUP = new(@"^\s*(///?|/\*+|\*+/?)|\*/\s*$|<[^>]+>", RegexOptions.Compiled);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Descriptors.STATEMENT_COMMENT, Descriptors.LONG_COMMENT, Descriptors.PONYTAIL_COMMENT);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxTreeAction(AnalyzeTree);
    }

    private static void AnalyzeTree(SyntaxTreeAnalysisContext context)
    {
        foreach (SyntaxToken token in context.Tree.GetRoot(context.CancellationToken).DescendantTokens())
        {
            bool isInBody = IsInBody(token);
            foreach (SyntaxTriviaList trivia in new[] { token.LeadingTrivia, token.TrailingTrivia })
            {
                int lines = 0;
                foreach (SyntaxTrivia comment in trivia.Where(IsComment))
                {
                    lines += CountTextLines(comment);
                    string text = comment.ToFullString();
                    if (text.IndexOf(PONYTAIL_MARKER, StringComparison.OrdinalIgnoreCase) >= 0)
                        context.ReportDiagnostic(Diagnostic.Create(Descriptors.PONYTAIL_COMMENT, comment.GetLocation()));

                    if (isInBody && !comment.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia))
                        context.ReportDiagnostic(Diagnostic.Create(Descriptors.STATEMENT_COMMENT, comment.GetLocation()));
                }

                if (lines > MAX_LINES)
                    context.ReportDiagnostic(Diagnostic.Create(Descriptors.LONG_COMMENT, trivia.First(IsComment).GetLocation(), MAX_LINES));
            }
        }
    }

    private static bool IsComment(SyntaxTrivia trivia) =>
        trivia.IsKind(SyntaxKind.SingleLineCommentTrivia)
        || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia)
        || trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia)
        || trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia);

    private static bool IsInBody(SyntaxToken token)
    {
        foreach (SyntaxNode node in token.Parent?.AncestorsAndSelf() ?? [])
        {
            if (node is LocalFunctionStatementSyntax localFunction && localFunction.GetFirstToken() == token)
                return false;

            if (node is BlockSyntax or ArrowExpressionClauseSyntax or GlobalStatementSyntax)
                return true;

            if (node is MemberDeclarationSyntax)
                return false;
        }

        return false;
    }

    private static int CountTextLines(SyntaxTrivia comment) =>
        comment.ToFullString()
            .Split('\n')
            .Count(line => MARKUP.Replace(line, string.Empty).Trim().Length > 0);
}
