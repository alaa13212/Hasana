using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Hasana.Analyzers.Tests;

/// <summary>Compiles source files and returns the ids of the Hasana diagnostics they raise.</summary>
internal static class AnalyzerRun
{
    private const string ASSEMBLY_NAME = "Sample";
    private const string ID_PREFIX = "HSN";
    private const string MARKER_SOURCE = "namespace Sample; public sealed class AssemblyMarker;";

    private static readonly ImmutableArray<DiagnosticAnalyzer> ANALYZERS =
    [
        new CommentAnalyzer(),
        new FileLayoutAnalyzer(),
        new NamingAnalyzer(),
        new ParameterObjectAnalyzer(),
        new EventAnalyzer(),
        new ControlFlowAnalyzer(),
    ];

    private static readonly MetadataReference[] REFERENCES = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
        .ToArray();

    public static async Task<string[]> IdsAsync(params (string Path, string Source)[] files)
    {
        SyntaxTree[] trees = files
            .Append((Path: "Sample/AssemblyMarker.cs", Source: MARKER_SOURCE))
            .Select(file => CSharpSyntaxTree.ParseText(file.Source, path: file.Path, cancellationToken: TestContext.Current.CancellationToken))
            .ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create(
            ASSEMBLY_NAME,
            trees,
            REFERENCES,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        ImmutableArray<Diagnostic> diagnostics = await compilation.WithAnalyzers(ANALYZERS).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        return diagnostics.Select(diagnostic => diagnostic.Id).Where(id => id.StartsWith(ID_PREFIX, StringComparison.Ordinal)).Distinct().Order().ToArray();
    }
}
