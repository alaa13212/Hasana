using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Hasana.Analyzers;

/// <summary>Reports a tool that only the MCP server or only the CLI would have.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AgentToolAnalyzer : ProductionCodeAnalyzerBase
{
    private const string TOOL_SETS = "Hasana.Application.Agents.Tools.IAgentToolSets";
    private const string TOOL_ATTRIBUTE = "AgentToolAttribute";
    private const string DESCRIPTION_ATTRIBUTE = "DescriptionAttribute";
    private const string MCP_TOOL = "McpServerTool";
    private const string MCP_TOOL_ATTRIBUTE = "McpServerToolAttribute";
    private const string CREATE = "Create";
    private const string CLI_SUFFIX = ".Cli";

    /// <summary>The type of the server that makes the tools of the MCP server from the tool sets.</summary>
    private const string TOOL_MAKER = "McpTools";

    /// <summary>The methods that give the MCP server tools other than ready-made ones.</summary>
    private static readonly string[] TOOL_REGISTRATIONS = ["WithToolsFromAssembly", "WithListToolsHandler", "WithCallToolHandler"];

    /// <summary>The types that send requests.</summary>
    private static readonly string[] SENDERS = ["HttpClient", "HttpMessageInvoker", "HttpClientJsonExtensions", "McpClient", "HttpClientTransport", "WebRequest"];

    /// <summary>The types of the CLI that send requests: one to sign in, one to call an <c>AgentTool</c>.</summary>
    private static readonly string[] CLI_SENDERS = ["OAuthRequests", "ToolCaller"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Descriptors.TOOL_OUTSIDE_SETS,
        Descriptors.UNMARKED_TOOL,
        Descriptors.CLI_REQUEST);

    protected override void Register(CompilationStartAnalysisContext context)
    {
        IEnumerable<ISymbol> members = context.Compilation.GetTypeByMetadataName(TOOL_SETS)?.GetMembers() ?? Enumerable.Empty<ISymbol>();
        HashSet<ITypeSymbol> sets = new(members.OfType<IPropertySymbol>().Select(property => property.Type), SymbolEqualityComparer.Default);
        context.RegisterSymbolAction(symbolContext => AnalyzeMethod(symbolContext, sets), SymbolKind.Method);
        context.RegisterSymbolAction(AnalyzeType, SymbolKind.NamedType);
        context.RegisterOperationAction(AnalyzeRegistration, OperationKind.Invocation);
        if ((context.Compilation.AssemblyName ?? string.Empty).EndsWith(CLI_SUFFIX, StringComparison.Ordinal))
            context.RegisterOperationAction(AnalyzeRequest, OperationKind.Invocation, OperationKind.ObjectCreation);
    }

    private static void AnalyzeMethod(SymbolAnalysisContext context, HashSet<ITypeSymbol> sets)
    {
        IMethodSymbol method = (IMethodSymbol)context.Symbol;
        bool isTool = HasAttribute(method, TOOL_ATTRIBUTE);
        bool isInSet = sets.Contains(method.ContainingType);
        if (HasAttribute(method, MCP_TOOL_ATTRIBUTE) || (isTool && !isInSet))
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.TOOL_OUTSIDE_SETS, method.Locations[0], method.Name));
        else if (isInSet && !(isTool && HasAttribute(method, DESCRIPTION_ATTRIBUTE)))
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.UNMARKED_TOOL, method.Locations[0], method.Name));
    }

    private static void AnalyzeType(SymbolAnalysisContext context)
    {
        INamedTypeSymbol type = (INamedTypeSymbol)context.Symbol;
        if (type.BaseType?.Name == MCP_TOOL)
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.TOOL_OUTSIDE_SETS, type.Locations[0], type.Name));
    }

    private static void AnalyzeRegistration(OperationAnalysisContext context)
    {
        IMethodSymbol method = ((IInvocationOperation)context.Operation).TargetMethod;
        bool isMakingTool = method.Name == CREATE && method.ContainingType.Name == MCP_TOOL && context.ContainingSymbol.ContainingType?.Name != TOOL_MAKER;
        bool isGenericRegistration = method is { Name: "WithTools", IsGenericMethod: true };
        if (isMakingTool || isGenericRegistration || TOOL_REGISTRATIONS.Contains(method.Name))
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.TOOL_OUTSIDE_SETS, context.Operation.Syntax.GetLocation(), method.Name));
    }

    private static void AnalyzeRequest(OperationAnalysisContext context)
    {
        INamedTypeSymbol? used = context.Operation is IInvocationOperation call ? call.TargetMethod.ContainingType : context.Operation.Type as INamedTypeSymbol;
        if (used is not null && SENDERS.Contains(used.Name) && !CLI_SENDERS.Contains(context.ContainingSymbol.ContainingType?.Name))
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.CLI_REQUEST, context.Operation.Syntax.GetLocation(), used.Name));
    }

    private static bool HasAttribute(ISymbol symbol, string name) => symbol.GetAttributes().Any(attribute => attribute.AttributeClass?.Name == name);
}
