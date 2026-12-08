using Hasana.RemoteService.Generator.Models;
using Microsoft.CodeAnalysis;

namespace Hasana.RemoteService.Generator;

/// <summary>
///     Writes the HTTP transport for <c>[RemoteService]</c> interfaces: proxies in the assembly that declares them, and
///     endpoints in any assembly that references Hasana.RemoteService.Server. A server finds interfaces declared in
///     other assemblies through their <c>[RemoteServiceManifest]</c> attributes.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class RemoteServiceGenerator : IIncrementalGenerator
{
    private const string SERVER_ASSEMBLY = "Hasana.RemoteService.Server";
    private const string GENERATED_NAMESPACE_SUFFIX = ".RemoteServices";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // ponytail: reads the whole compilation on every change; move to ForAttributeWithMetadataName if editing slows.
        IncrementalValueProvider<GeneratedSources> sources = context.CompilationProvider.Select(static (compilation, _) => Build(compilation));
        context.RegisterSourceOutput(sources, static (output, generated) =>
        {
            if (generated.Client is not null)
                output.AddSource("RemoteServiceProxies.g.cs", generated.Client);
            if (generated.Server is not null)
                output.AddSource("RemoteServiceEndpoints.g.cs", generated.Server);
        });
    }

    private static GeneratedSources Build(Compilation compilation)
    {
        INamedTypeSymbol? attribute = compilation.GetTypeByMetadataName(ServiceReader.REMOTE_SERVICE_ATTRIBUTE);
        INamedTypeSymbol? manifest = compilation.GetTypeByMetadataName(ServiceReader.MANIFEST_ATTRIBUTE);
        if (attribute is null || manifest is null)
            return new GeneratedSources(null, null);

        string generatedNamespace = compilation.AssemblyName + GENERATED_NAMESPACE_SUFFIX;
        List<INamedTypeSymbol> declared = ServiceReader.DeclaredInterfaces(compilation, attribute);
        string? client = declared.Count == 0
            ? null
            : ClientEmitter.Emit(generatedNamespace, declared.Select(ServiceReader.Describe).ToList());

        bool isServer = compilation.SourceModule.ReferencedAssemblySymbols.Any(assembly => assembly.Name == SERVER_ASSEMBLY);
        if (!isServer)
            return new GeneratedSources(client, null);

        List<ServiceModel> hosted = declared
            .Concat(ServiceReader.ReferencedInterfaces(compilation, manifest))
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
            .Select(ServiceReader.Describe)
            .ToList();
        return new GeneratedSources(client, hosted.Count == 0 ? null : ServerEmitter.Emit(generatedNamespace, hosted));
    }
}
