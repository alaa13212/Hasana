using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Hasana.Analyzers;

/// <summary>Reports saves and bulk changes of tasks and projects made outside the changes module.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class WorkChangeAnalyzer : DiagnosticAnalyzer
{
    private const string WORK_RECORD = "Hasana.Domain.IWorkRecord";
    private const string DB_CONTEXT = "Microsoft.EntityFrameworkCore.DbContext";
    private const string DB_SET = "Microsoft.EntityFrameworkCore.DbSet`1";
    private const string MODULE_NAMESPACE = "Hasana.Infrastructure.Changes";
    private const string TEST_SUFFIX = "Tests";

    private static readonly string[] SAVES = ["SaveChanges", "SaveChangesAsync"];
    private static readonly string[] BULK_CHANGES = ["ExecuteUpdate", "ExecuteUpdateAsync", "ExecuteDelete", "ExecuteDeleteAsync"];
    private static readonly string[] SET_CHANGES = ["Add", "AddAsync", "AddRange", "AddRangeAsync", "Attach", "AttachRange", "Remove", "RemoveRange", "Update", "UpdateRange"];
    private static readonly string[] LIST_CHANGES = ["Add", "AddRange", "Clear", "Insert", "Remove", "RemoveAll", "RemoveAt", "RemoveRange"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Descriptors.WORK_SAVE,
        Descriptors.WORK_BULK_CHANGE);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(Start);
    }

    private static void Start(CompilationStartAnalysisContext context)
    {
        if (context.Compilation.GetTypeByMetadataName(WORK_RECORD) is not { } workRecord
            || (context.Compilation.AssemblyName ?? string.Empty).EndsWith(TEST_SUFFIX, StringComparison.Ordinal))
            return;

        Types types = new(workRecord, context.Compilation.GetTypeByMetadataName(DB_CONTEXT), context.Compilation.GetTypeByMetadataName(DB_SET));
        context.RegisterOperationAction(operationContext => AnalyzeInvocation(operationContext, types), OperationKind.Invocation);
        context.RegisterOperationAction(operationContext => AnalyzeAssignment(operationContext, types),
            OperationKind.SimpleAssignment, OperationKind.CompoundAssignment, OperationKind.CoalesceAssignment, OperationKind.Increment, OperationKind.Decrement);
        context.RegisterCompilationEndAction(endContext => ReportSaves(endContext, types));
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, Types types)
    {
        if (IsInModule(context.ContainingSymbol))
            return;

        IInvocationOperation invocation = (IInvocationOperation)context.Operation;
        IMethodSymbol method = invocation.TargetMethod;
        ITypeSymbol? receiver = invocation.Instance?.Type;
        if (BULK_CHANGES.Contains(method.Name) && method.TypeArguments.Concat(method.ContainingType.TypeArguments).Any(types.IsWork))
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.WORK_BULK_CHANGE, invocation.Syntax.GetLocation()));
        else if (SAVES.Contains(method.Name) && types.IsContext(receiver))
            types.Saves.Add((TopType(context.ContainingSymbol), invocation.Syntax.GetLocation()));
        else if (IsChange(invocation, types))
            types.AddWriter(context.ContainingSymbol);
        else
            types.Calls.Add((TopType(context.ContainingSymbol), method.ReducedFrom ?? method.OriginalDefinition));
    }

    /// <summary>Whether the call changes a task or project: through a set, the context, a list it holds, or a method of its own.</summary>
    private static bool IsChange(IInvocationOperation invocation, Types types)
    {
        string name = invocation.TargetMethod.Name;
        if (invocation.Instance is not { Type: { } receiver } instance)
            return false;

        if (types.IsSet(receiver))
            return SET_CHANGES.Contains(name) && ((INamedTypeSymbol)receiver).TypeArguments.Any(types.IsWork);

        if (types.IsContext(receiver))
            return SET_CHANGES.Contains(name) && invocation.Arguments.Any(argument => types.IsWork(Unconverted(argument.Value).Type));

        if (instance is IPropertyReferenceOperation { Property.ContainingType: var owner } && types.IsWork(owner) && LIST_CHANGES.Contains(name))
            return true;

        return types.IsWork(receiver) && invocation.TargetMethod is { MethodKind: MethodKind.Ordinary } method && types.IsWork(method.ContainingType);
    }

    private static void AnalyzeAssignment(OperationAnalysisContext context, Types types)
    {
        IOperation target = context.Operation switch
        {
            IAssignmentOperation assignment => assignment.Target,
            _ => ((IIncrementOrDecrementOperation)context.Operation).Target,
        };
        if (!IsInModule(context.ContainingSymbol) && target is IPropertyReferenceOperation { Property.ContainingType: var owner } && types.IsWork(owner))
            types.AddWriter(context.ContainingSymbol);
    }

    private static void ReportSaves(CompilationAnalysisContext context, Types types)
    {
        HashSet<ISymbol> writing = types.WritingMembers();
        HashSet<ISymbol> callers = new(types.Calls.Where(call => writing.Contains(call.Target)).Select(call => call.Caller), SymbolEqualityComparer.Default);
        foreach ((INamedTypeSymbol type, Location location) in types.Saves)
        {
            if (types.Writers.ContainsKey(type) || callers.Contains(type))
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.WORK_SAVE, location, type.Name));
        }
    }

    private static IOperation Unconverted(IOperation value) => value is IConversionOperation conversion ? conversion.Operand : value;

    private static bool IsInModule(ISymbol symbol) => symbol.ContainingNamespace?.ToDisplayString() == MODULE_NAMESPACE;

    private static INamedTypeSymbol TopType(ISymbol symbol)
    {
        INamedTypeSymbol type = symbol as INamedTypeSymbol ?? symbol.ContainingType;
        while (type.ContainingType is { } outer)
            type = outer;

        return type;
    }

    /// <summary>The types the rule reads, and what each compiled type does.</summary>
    private sealed class Types(INamedTypeSymbol workRecord, INamedTypeSymbol? dbContext, INamedTypeSymbol? dbSet)
    {
        public ConcurrentDictionary<INamedTypeSymbol, bool> Writers { get; } = new(SymbolEqualityComparer.Default);

        public ConcurrentBag<(INamedTypeSymbol Type, Location Location)> Saves { get; } = new();

        public ConcurrentBag<(INamedTypeSymbol Caller, IMethodSymbol Target)> Calls { get; } = new();

        private ConcurrentDictionary<IMethodSymbol, bool> WritingMethods { get; } = new(SymbolEqualityComparer.Default);

        /// <summary>Notes that <paramref name="symbol" /> changes a task or project itself.</summary>
        public void AddWriter(ISymbol symbol)
        {
            Writers.TryAdd(TopType(symbol), true);
            if (symbol is IMethodSymbol method)
                WritingMethods.TryAdd(method.OriginalDefinition, true);
        }

        /// <summary>The methods that change a task or project, with the interface methods they implement.</summary>
        public HashSet<ISymbol> WritingMembers()
        {
            HashSet<ISymbol> members = new(WritingMethods.Keys, SymbolEqualityComparer.Default);
            foreach (IMethodSymbol method in WritingMethods.Keys)
            {
                INamedTypeSymbol type = method.ContainingType;
                members.UnionWith(type.AllInterfaces
                    .SelectMany(contract => contract.GetMembers().OfType<IMethodSymbol>())
                    .Where(member => SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(member), method)));
            }

            return members;
        }

        public bool IsWork(ITypeSymbol? type) =>
            type is not null && (SymbolEqualityComparer.Default.Equals(type, workRecord) || type.AllInterfaces.Contains(workRecord, SymbolEqualityComparer.Default));

        public bool IsSet(ITypeSymbol type) => SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, dbSet);

        public bool IsContext(ITypeSymbol? type)
        {
            for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
            {
                if (SymbolEqualityComparer.Default.Equals(current, dbContext))
                    return true;
            }

            return false;
        }
    }
}
