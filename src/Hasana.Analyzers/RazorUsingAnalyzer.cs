using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Hasana.Analyzers;

/// <summary>Reports an <c>@using</c> of a Razor component that neither its C# nor its tags need.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RazorUsingAnalyzer : DiagnosticAnalyzer
{
    private const string UNUSED_USING = "CS8019";
    private const string SHARED_IMPORTS = "_Imports.razor";

    /// <summary>The ends of the two files a component compiles to: its markup, and its code with what it injects.</summary>
    private static readonly string[] COMPONENT_SUFFIXES = ["_razor.g.cs", "_razor.decl.g.cs"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.UNUSED_RAZOR_USING);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            ConcurrentDictionary<string, bool> used = new();
            ConcurrentDictionary<string, NameSyntax> unused = new();
            start.RegisterSemanticModelAction(model => ReadUsings(model, used, unused));
            start.RegisterCompilationEndAction(end =>
            {
                foreach (KeyValuePair<string, NameSyntax> name in unused.Where(name => !used.ContainsKey(name.Key)))
                    end.ReportDiagnostic(Diagnostic.Create(Descriptors.UNUSED_RAZOR_USING, name.Value.GetLocation(), $"using {name.Value}"));
            });
        });
    }

    /// <summary>Sorts the component's own usings, by their place in its file, into those this compiled file of it needs and those it does not.</summary>
    private static void ReadUsings(SemanticModelAnalysisContext context, ConcurrentDictionary<string, bool> used, ConcurrentDictionary<string, NameSyntax> unused)
    {
        SyntaxTree tree = context.SemanticModel.SyntaxTree;
        if (!COMPONENT_SUFFIXES.Any(suffix => tree.FilePath.EndsWith(suffix, StringComparison.Ordinal)))
            return;

        NameSyntax[] names = tree.GetRoot(context.CancellationToken).DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .OfType<UsingDirectiveSyntax>()
            .Select(directive => directive.Name)
            .OfType<NameSyntax>()
            .Where(IsOfComponent)
            .ToArray();
        if (names.Length == 0)
            return;

        string code = tree.GetText(context.CancellationToken).ToString();
        ImmutableArray<Diagnostic> diagnostics = context.SemanticModel.GetDiagnostics(cancellationToken: context.CancellationToken);
        foreach (NameSyntax name in names)
        {
            string place = name.GetLocation().GetMappedLineSpan().ToString();
            bool isUnused = diagnostics.Any(diagnostic => diagnostic.Id == UNUSED_USING && diagnostic.Location.SourceSpan.Contains(name.Span));
            if (isUnused && code.IndexOf($"global::{name}.", StringComparison.Ordinal) < 0)
                unused.TryAdd(place, name);
            else
                used.TryAdd(place, true);
        }
    }

    /// <summary>Whether the component itself has the using, not the file its folder shares or the Razor compiler.</summary>
    private static bool IsOfComponent(NameSyntax name)
    {
        FileLinePositionSpan place = name.GetLocation().GetMappedLineSpan();
        return place.HasMappedPath && !place.Path.EndsWith(SHARED_IMPORTS, StringComparison.Ordinal);
    }
}
