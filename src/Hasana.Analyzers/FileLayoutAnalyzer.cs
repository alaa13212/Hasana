using System.Collections.Immutable;
using Hasana.Analyzers.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Hasana.Analyzers;

/// <summary>Reports breaches of the File Layout and Projects rules.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FileLayoutAnalyzer : DiagnosticAnalyzer
{
    private const string MARKER_NAME = "AssemblyMarker";
    private const string REGISTRATION_PATH = "/DependencyInjection/ServiceCollectionExtensions.cs";
    private const string HELPER_FOLDER = "/Extensions/";
    private const string SERVICE_COLLECTION = "Microsoft.Extensions.DependencyInjection.IServiceCollection";

    private static readonly string[] RANK_NAMES =
    [
        "",
        "constants",
        "static fields and properties",
        "events",
        "instance fields",
        "instance properties",
        "constructors",
        "public methods",
        "non-public methods",
        "nested types",
    ];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Descriptors.HANDWRITTEN_PARTIAL,
        Descriptors.FILE_NAME,
        Descriptors.MEMBER_ORDER,
        Descriptors.ASSEMBLY_MARKER,
        Descriptors.REGISTRATION_FILE,
        Descriptors.HELPER_FOLDER,
        Descriptors.REGION);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzePartial, SymbolKind.NamedType);
        context.RegisterSymbolAction(AnalyzeExtensionMethod, SymbolKind.Method);
        context.RegisterSyntaxTreeAction(AnalyzeFileName);
        context.RegisterSyntaxTreeAction(AnalyzeRegions);
        context.RegisterSyntaxNodeAction(
            AnalyzeMemberOrder,
            SyntaxKind.ClassDeclaration,
            SyntaxKind.StructDeclaration,
            SyntaxKind.RecordDeclaration,
            SyntaxKind.RecordStructDeclaration,
            SyntaxKind.InterfaceDeclaration);
        context.RegisterCompilationAction(AnalyzeAssemblyMarker);
    }

    private static void AnalyzePartial(SymbolAnalysisContext context)
    {
        ImmutableArray<SyntaxReference> parts = context.Symbol.DeclaringSyntaxReferences;
        bool isPartial = parts.Any(part => part.GetSyntax() is TypeDeclarationSyntax type && type.Modifiers.Any(SyntaxKind.PartialKeyword));
        if (!isPartial || parts.Any(part => part.SyntaxTree.IsGenerated()))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Descriptors.HANDWRITTEN_PARTIAL, context.Symbol.Locations[0], context.Symbol.Name));
    }

    private static void AnalyzeExtensionMethod(SymbolAnalysisContext context)
    {
        IMethodSymbol method = (IMethodSymbol)context.Symbol;
        if (!method.IsExtensionMethod || method.Locations.Length == 0 || !method.Locations[0].IsInSource)
            return;

        string path = method.Locations[0].SourceTree!.NormalisedPath();
        bool isRegistration = method.Parameters[0].Type.ToDisplayString() == SERVICE_COLLECTION;
        if (isRegistration && !path.EndsWith(REGISTRATION_PATH, StringComparison.OrdinalIgnoreCase))
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.REGISTRATION_FILE, method.Locations[0], method.Name));
        else if (!isRegistration && path.IndexOf(HELPER_FOLDER, StringComparison.OrdinalIgnoreCase) < 0)
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.HELPER_FOLDER, method.Locations[0], method.Name));
    }

    private static void AnalyzeFileName(SyntaxTreeAnalysisContext context)
    {
        SyntaxNode root = context.Tree.GetRoot(context.CancellationToken);
        MemberDeclarationSyntax? first = root.DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .OfType<MemberDeclarationSyntax>()
            .FirstOrDefault(member => member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax);
        if (first is null)
            return;

        string typeName = first is BaseTypeDeclarationSyntax type ? type.Identifier.Text : ((DelegateDeclarationSyntax)first).Identifier.Text;
        string fileName = Path.GetFileName(context.Tree.FilePath);
        int dot = fileName.IndexOf('.');
        string stem = dot < 0 ? fileName : fileName.Substring(0, dot);
        if (stem == typeName || stem.EndsWith("_" + typeName, StringComparison.Ordinal))
            return;

        Location location = first is BaseTypeDeclarationSyntax named ? named.Identifier.GetLocation() : first.GetLocation();
        context.ReportDiagnostic(Diagnostic.Create(Descriptors.FILE_NAME, location, typeName));
    }

    private static void AnalyzeRegions(SyntaxTreeAnalysisContext context)
    {
        SyntaxNode root = context.Tree.GetRoot(context.CancellationToken);
        for (DirectiveTriviaSyntax? directive = root.GetFirstDirective(); directive is not null; directive = directive.GetNextDirective())
        {
            if (directive is RegionDirectiveTriviaSyntax)
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.REGION, directive.GetLocation()));
        }
    }

    private static void AnalyzeMemberOrder(SyntaxNodeAnalysisContext context)
    {
        TypeDeclarationSyntax type = (TypeDeclarationSyntax)context.Node;
        MemberGroup highest = MemberGroup.None;
        string? previousNestedName = null;
        foreach (MemberDeclarationSyntax member in type.Members)
        {
            MemberGroup rank = Rank(member, context.SemanticModel);
            if (rank == MemberGroup.None)
                continue;

            if (rank < highest)
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.MEMBER_ORDER, member.GetFirstToken().GetLocation(), RANK_NAMES[(int)rank], RANK_NAMES[(int)highest]));
            else
                highest = rank;

            if (member is not BaseTypeDeclarationSyntax nested)
                continue;

            string name = nested.Identifier.Text;
            if (previousNestedName is not null && string.CompareOrdinal(name, previousNestedName) < 0)
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.MEMBER_ORDER, nested.Identifier.GetLocation(), "nested types sorted by name", previousNestedName));

            previousNestedName = name;
        }
    }

    private static void AnalyzeAssemblyMarker(CompilationAnalysisContext context)
    {
        string assemblyName = context.Compilation.AssemblyName ?? string.Empty;
        if (context.Compilation.GetTypeByMetadataName($"{assemblyName}.{MARKER_NAME}") is not null)
            return;

        context.ReportDiagnostic(Diagnostic.Create(Descriptors.ASSEMBLY_MARKER, Location.None, assemblyName));
    }

    private static MemberGroup Rank(MemberDeclarationSyntax member, SemanticModel model)
    {
        bool isStatic = member.Modifiers.Any(SyntaxKind.StaticKeyword);
        return member switch
        {
            FieldDeclarationSyntax field when field.Modifiers.Any(SyntaxKind.ConstKeyword) => MemberGroup.Constants,
            FieldDeclarationSyntax or PropertyDeclarationSyntax when isStatic => MemberGroup.StaticFieldsAndProperties,
            EventFieldDeclarationSyntax or EventDeclarationSyntax => MemberGroup.Events,
            FieldDeclarationSyntax => MemberGroup.InstanceFields,
            PropertyDeclarationSyntax or IndexerDeclarationSyntax => MemberGroup.InstanceProperties,
            ConstructorDeclarationSyntax or DestructorDeclarationSyntax => MemberGroup.Constructors,
            BaseMethodDeclarationSyntax method => model.GetDeclaredSymbol(method)?.DeclaredAccessibility == Accessibility.Public ? MemberGroup.PublicMethods : MemberGroup.NonPublicMethods,
            BaseTypeDeclarationSyntax or DelegateDeclarationSyntax => MemberGroup.NestedTypes,
            _ => MemberGroup.None,
        };
    }

    /// <summary>The File Layout groups, in the order members appear.</summary>
    private enum MemberGroup
    {
        None,
        Constants,
        StaticFieldsAndProperties,
        Events,
        InstanceFields,
        InstanceProperties,
        Constructors,
        PublicMethods,
        NonPublicMethods,
        NestedTypes,
    }
}
