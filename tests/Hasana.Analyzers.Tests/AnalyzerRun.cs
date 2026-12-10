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

    private static readonly ImmutableArray<DiagnosticAnalyzer> ANALYZERS =
    [
        new CommentAnalyzer(),
        new FileLayoutAnalyzer(),
        new NamingAnalyzer(),
        new ParameterObjectAnalyzer(),
        new EventAnalyzer(),
        new ControlFlowAnalyzer(),
        new LayeringAnalyzer(),
        new RepeatedBodyAnalyzer(),
    ];

    private static readonly MetadataReference[] REFERENCES = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
        .ToArray();

    public static Task<string[]> IdsAsync(params (string Path, string Source)[] files) => IdsInAsync(ASSEMBLY_NAME, files);

    /// <summary>The ids raised when the files compile into the named assembly.</summary>
    public static async Task<string[]> IdsInAsync(string assemblyName, params (string Path, string Source)[] files)
    {
        SyntaxTree[] trees = files
            .Append((Path: "Sample/AssemblyMarker.cs", Source: $"namespace {assemblyName}; public sealed class AssemblyMarker;"))
            .Select(file => CSharpSyntaxTree.ParseText(file.Source, path: file.Path, cancellationToken: TestContext.Current.CancellationToken))
            .ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName,
            trees,
            REFERENCES,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        ImmutableArray<Diagnostic> diagnostics = await compilation.WithAnalyzers(ANALYZERS).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        return diagnostics.Select(diagnostic => diagnostic.Id).Where(id => id.StartsWith(ID_PREFIX, StringComparison.Ordinal)).Distinct().Order().ToArray();
    }
}
