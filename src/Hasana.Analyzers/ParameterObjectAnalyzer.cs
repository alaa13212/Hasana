using System.Collections.Immutable;
using Hasana.Analyzers.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Hasana.Analyzers;

/// <summary>Reports methods that take three or more data parameters, except tests and agents' tools, whose parameters are published by name.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ParameterObjectAnalyzer : DiagnosticAnalyzer
{
    private const int MAX_DATA_PARAMETERS = 2;
    private const string TEST_FRAMEWORK_NAMESPACE = "Xunit";
    private const string AGENT_TOOL_ATTRIBUTE = "McpServerToolAttribute";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.PARAMETER_OBJECT);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeMethod, SyntaxKind.MethodDeclaration, SyntaxKind.LocalFunctionStatement);
    }

    private static void AnalyzeMethod(SyntaxNodeAnalysisContext context)
    {
        if (context.SemanticModel.GetDeclaredSymbol(context.Node, context.CancellationToken) is not IMethodSymbol method)
            return;

        bool isGeneratorStub = method.IsPartialDefinition && method.PartialImplementationPart is null;
        if (method.IsInherited() || isGeneratorStub || method.GetAttributes().Any(attribute => IsTestAttribute(attribute) || attribute.AttributeClass?.Name == AGENT_TOOL_ATTRIBUTE))
            return;

        int count = method.Parameters.Count(parameter => !IsReceiver(parameter) && !IsCancellationToken(parameter));
        if (count <= MAX_DATA_PARAMETERS)
            return;

        context.ReportDiagnostic(Diagnostic.Create(Descriptors.PARAMETER_OBJECT, method.Locations[0], method.Name, count));
    }

    private static bool IsReceiver(IParameterSymbol parameter) => parameter.IsThis || (parameter.Ordinal == 0 && ((IMethodSymbol)parameter.ContainingSymbol).IsExtensionMethod);

    private static bool IsCancellationToken(IParameterSymbol parameter) =>
        parameter.Type.ToDisplayString() == typeof(CancellationToken).FullName;

    private static bool IsTestAttribute(AttributeData attribute) =>
        attribute.AttributeClass?.ContainingNamespace.ToDisplayString().StartsWith(TEST_FRAMEWORK_NAMESPACE, StringComparison.Ordinal) == true;
}
