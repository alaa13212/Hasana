using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Hasana.Analyzers;

/// <summary>Reports bodies without braces that span more than one line, and braces around a body that is one statement on one line.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ControlFlowAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.MULTILINE_BODY, Descriptors.REDUNDANT_BRACES);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(
            AnalyzeBody,
            SyntaxKind.IfStatement,
            SyntaxKind.ElseClause,
            SyntaxKind.ForStatement,
            SyntaxKind.ForEachStatement,
            SyntaxKind.WhileStatement,
            SyntaxKind.DoStatement,
            SyntaxKind.UsingStatement,
            SyntaxKind.LockStatement,
            SyntaxKind.FixedStatement);
    }

    private static void AnalyzeBody(SyntaxNodeAnalysisContext context)
    {
        StatementSyntax? body = BodyOf(context.Node);
        if (body is BlockSyntax block)
        {
            if (Branches(context.Node).All(branch => branch is not BlockSyntax braced || IsRedundant(braced)))
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.REDUNDANT_BRACES, block.OpenBraceToken.GetLocation()));
            return;
        }

        if (body is null or IfStatementSyntax { Parent: ElseClauseSyntax } || IsOnOneLine(body))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Descriptors.MULTILINE_BODY, body.GetFirstToken().GetLocation()));
    }

    private static StatementSyntax? BodyOf(SyntaxNode node) => node switch
    {
        IfStatementSyntax statement => statement.Statement,
        ElseClauseSyntax clause => clause.Statement,
        CommonForEachStatementSyntax statement => statement.Statement,
        ForStatementSyntax statement => statement.Statement,
        WhileStatementSyntax statement => statement.Statement,
        DoStatementSyntax statement => statement.Statement,
        UsingStatementSyntax statement => statement.Statement,
        LockStatementSyntax statement => statement.Statement,
        FixedStatementSyntax statement => statement.Statement,
        _ => null,
    };

    /// <summary>The bodies that have braces together: every branch of an if statement, or the one body of another statement.</summary>
    private static IEnumerable<StatementSyntax> Branches(SyntaxNode node)
    {
        SyntaxNode? current = node;
        while (current is ElseClauseSyntax or IfStatementSyntax { Parent: ElseClauseSyntax })
            current = current.Parent;

        while (current is not null && BodyOf(current) is { } body)
        {
            if (current is ElseClauseSyntax && body is IfStatementSyntax)
            {
                current = body;
                continue;
            }

            yield return body;
            current = (current as IfStatementSyntax)?.Else;
        }
    }

    /// <summary>Whether the block holds only one statement, on one line, that may stand without braces.</summary>
    private static bool IsRedundant(BlockSyntax block) =>
        block.Statements.Count == 1
        && block.Statements[0] is not (LocalDeclarationStatementSyntax or LocalFunctionStatementSyntax or LabeledStatementSyntax or IfStatementSyntax or BlockSyntax)
        && IsOnOneLine(block.Statements[0])
        && !block.ContainsDirectives;

    private static bool IsOnOneLine(StatementSyntax statement)
    {
        FileLinePositionSpan lines = statement.GetLocation().GetLineSpan();
        return lines.StartLinePosition.Line == lines.EndLinePosition.Line;
    }
}
