using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Emit;

namespace Hasana.Analyzers.Tests;

/// <summary>Compiles source files and returns the ids of the Hasana diagnostics they raise.</summary>
internal static class AnalyzerRun
{
    private const string ASSEMBLY_NAME = "Sample";
    private const string ID_PREFIX = "HSN";
    private const string ANALYZER_EXCEPTION = "AD0001";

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
        new ServiceAnalyzer(),
        new WorkChangeAnalyzer(),
        new ResultRecordFactoryAnalyzer(),
        new IsolatedNameAnalyzer(),
        new HiddenNameAnalyzer(),
        new RedundantArgumentAnalyzer(),
        new DateCultureAnalyzer(),
        new GenericStaticAnalyzer(),
        new RazorUsingAnalyzer(),
        new AgentToolAnalyzer(),
        new PageEventAnalyzer(),
    ];

    private static readonly MetadataReference[] REFERENCES = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
        .ToArray();

    public static Task<string[]> IdsAsync(params (string Path, string Source)[] files) => IdsInAsync(ASSEMBLY_NAME, files);

    /// <summary>The ids raised when the files compile into the named assembly.</summary>
    public static Task<string[]> IdsInAsync(string assemblyName, params (string Path, string Source)[] files) =>
        IdsAsync(Compile(assemblyName, files));

    /// <summary>What the diagnostics with the id say about the files.</summary>
    public static async Task<string[]> MessagesAsync(string id, params (string Path, string Source)[] files) =>
        (await DiagnosticsAsync(Compile(ASSEMBLY_NAME, files))).Where(diagnostic => diagnostic.Id == id).Select(diagnostic => diagnostic.GetMessage()).ToArray();

    /// <summary>The ids raised in the last assembly when each compiles against those before it, as a layer compiles against the layers below it.</summary>
    public static Task<string[]> IdsAboveAsync(params (string Name, string Source)[] layers)
    {
        List<MetadataReference> below = [];
        foreach ((string name, string source) in layers[..^1])
            below.Add(Emit(Compile(name, [("Lower/Lower.cs", source)]).AddReferences(below)));

        (string upperName, string upperSource) = layers[^1];
        return IdsAsync(Compile(upperName, [("Sample/Upper.cs", upperSource)]).AddReferences(below));
    }

    /// <summary>The compiled assembly.</summary>
    private static PortableExecutableReference Emit(CSharpCompilation compilation)
    {
        using MemoryStream image = new();
        EmitResult result = compilation.Emit(image, cancellationToken: TestContext.Current.CancellationToken);
        if (!result.Success)
            throw new InvalidOperationException(string.Join(Environment.NewLine, result.Diagnostics));

        return MetadataReference.CreateFromImage(image.ToArray());
    }

    private static CSharpCompilation Compile(string assemblyName, (string Path, string Source)[] files)
    {
        SyntaxTree[] trees = files
            .Append((Path: "Sample/AssemblyMarker.cs", Source: $"namespace {assemblyName}; public sealed class AssemblyMarker;"))
            .Select(file => CSharpSyntaxTree.ParseText(file.Source, path: file.Path, cancellationToken: TestContext.Current.CancellationToken))
            .ToArray();
        return CSharpCompilation.Create(assemblyName, trees, REFERENCES, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    private static async Task<string[]> IdsAsync(CSharpCompilation compilation) =>
        (await DiagnosticsAsync(compilation)).Select(diagnostic => diagnostic.Id).Where(id => id.StartsWith(ID_PREFIX, StringComparison.Ordinal)).Distinct().Order().ToArray();

    private static async Task<ImmutableArray<Diagnostic>> DiagnosticsAsync(CSharpCompilation compilation)
    {
        ImmutableArray<Diagnostic> diagnostics = await compilation.WithAnalyzers(ANALYZERS).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        Diagnostic? crash = diagnostics.FirstOrDefault(diagnostic => diagnostic.Id == ANALYZER_EXCEPTION);
        if (crash is not null)
            throw new InvalidOperationException(crash.GetMessage());

        return diagnostics;
    }
}
