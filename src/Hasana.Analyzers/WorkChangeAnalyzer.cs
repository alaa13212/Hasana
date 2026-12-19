using System.Collections.Concurrent;
using System.Collections.Immutable;
using Hasana.Analyzers.Extensions;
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

        Types types = new(context.Compilation, workRecord, context.Compilation.GetTypeByMetadataName(DB_CONTEXT), context.Compilation.GetTypeByMetadataName(DB_SET));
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
            types.Saves.Add((context.ContainingSymbol.OutermostType(), invocation.Syntax.GetLocation()));
        else if (IsChange(invocation, types) || types.IsOutsideChangeThroughInterface(invocation))
            types.AddWriter(context.ContainingSymbol);
        else
            types.Calls.Add((context.ContainingSymbol.OriginalDefinition, (method.ReducedFrom ?? method).OriginalDefinition));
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
        if (!IsInModule(context.ContainingSymbol) && target is IPropertyReferenceOperation { Property.ContainingType: var owner } && types.IsWorkOrPartOfIt(owner))
            types.AddWriter(context.ContainingSymbol);
    }

    private static void ReportSaves(CompilationAnalysisContext context, Types types)
    {
        HashSet<INamedTypeSymbol> writers = types.WritingTypes();
        foreach ((INamedTypeSymbol type, Location location) in types.Saves)
        {
            if (writers.Contains(type))
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.WORK_SAVE, location, type.Name));
        }
    }

    private static IOperation Unconverted(IOperation value) => value is IConversionOperation conversion ? conversion.Operand : value;

    private static bool IsInModule(ISymbol symbol) => symbol.ContainingNamespace?.ToDisplayString() == MODULE_NAMESPACE;

    /// <summary>The types the rule reads, and what each compiled type does.</summary>
    private sealed class Types(Compilation compilation, INamedTypeSymbol workRecord, INamedTypeSymbol? dbContext, INamedTypeSymbol? dbSet)
    {
        public ConcurrentBag<(INamedTypeSymbol Type, Location Location)> Saves { get; } = new();

        public ConcurrentBag<(ISymbol Caller, ISymbol Target)> Calls { get; } = new();

        private ConcurrentDictionary<ISymbol, bool> Writers { get; } = new(SymbolEqualityComparer.Default);

        private Lazy<HashSet<ISymbol>> SettableInterfaces { get; } = new(() => SettableWorkInterfaces(workRecord, compilation));

        /// <summary>Notes that <paramref name="symbol" /> changes a task or project itself.</summary>
        public void AddWriter(ISymbol symbol) => Writers.TryAdd(symbol.OriginalDefinition, true);

        /// <summary>The types with a member that changes a task or project, itself or through any number of calls.</summary>
        public HashSet<INamedTypeSymbol> WritingTypes()
        {
            ILookup<ISymbol, ISymbol> callers = Calls.ToLookup(call => call.Target, call => call.Caller, SymbolEqualityComparer.Default);
            HashSet<ISymbol> writing = new(Writers.Keys, SymbolEqualityComparer.Default);
            Queue<ISymbol> unfollowed = new(writing);
            while (unfollowed.Count > 0)
            {
                ISymbol member = unfollowed.Dequeue();
                foreach (ISymbol next in callers[member].Concat(ContractsOf(member)))
                {
                    if (writing.Add(next))
                        unfollowed.Enqueue(next);
                }
            }

            return new HashSet<INamedTypeSymbol>(writing.Select(member => member.OutermostType()), SymbolEqualityComparer.Default);
        }

        /// <summary>
        ///     Whether the method is compiled elsewhere and takes what tasks or projects are through an interface it can set, as
        ///     numbering a list does.
        /// </summary>
        public bool IsOutsideChangeThroughInterface(IInvocationOperation invocation) =>
            !SymbolEqualityComparer.Default.Equals(invocation.TargetMethod.ContainingAssembly, compilation.Assembly)
            && invocation.Arguments.Any(argument => argument.Parameter is { } parameter
                && TakesSettableInterface(ElementOf(parameter.OriginalDefinition.Type))
                && !(Unconverted(argument.Value).Type is { } given && IsPlainNonWork(ElementOf(given))));

        /// <summary>Whether the type is a class that is neither a task nor a project, nor part of one: numbering its list changes none.</summary>
        private bool IsPlainNonWork(ITypeSymbol? type) =>
            type is { TypeKind: TypeKind.Class } && !IsWork(type) && !IsWorkOrPartOfIt(type);

        /// <summary>Whether a property of the type is one of a task or project: its own, or of an interface it sets them through.</summary>
        public bool IsWorkOrPartOfIt(ITypeSymbol type) => IsWork(type) || SettableInterfaces.Value.Contains(type.OriginalDefinition);

        public bool IsWork(ITypeSymbol? type) =>
            type is not null && (SymbolEqualityComparer.Default.Equals(type, workRecord) || type.AllInterfaces.Contains(workRecord, SymbolEqualityComparer.Default));

        public bool IsSet(ITypeSymbol type) => SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, dbSet);

        public bool IsContext(ITypeSymbol? type) =>
            type is not null && (SymbolEqualityComparer.Default.Equals(type, dbContext) || type.DerivesFrom(dbContext));

        /// <summary>Whether the type is one of the settable interfaces, or a type parameter constrained to one.</summary>
        private bool TakesSettableInterface(ITypeSymbol type) =>
            SettableInterfaces.Value.Contains(type.OriginalDefinition)
            || type is ITypeParameterSymbol parameter && parameter.ConstraintTypes.Any(TakesSettableInterface);

        /// <summary>The interface methods the method implements.</summary>
        private static IEnumerable<ISymbol> ContractsOf(ISymbol member) =>
            member.ContainingType.AllInterfaces
                .SelectMany(contract => contract.GetMembers().OfType<IMethodSymbol>())
                .Where(contract => SymbolEqualityComparer.Default.Equals(member.ContainingType.FindImplementationForInterfaceMember(contract), member));

        /// <summary>What a parameter of the type takes: its items when it is a list, else itself.</summary>
        private static ITypeSymbol ElementOf(ITypeSymbol type) => type switch
        {
            IArrayTypeSymbol array => array.ElementType,
            INamedTypeSymbol { TypeArguments.Length: 1 } list => list.TypeArguments[0],
            _ => type,
        };

        /// <summary>The interfaces with a settable property that a task or project, or part of one, implements.</summary>
        private static HashSet<ISymbol> SettableWorkInterfaces(INamedTypeSymbol workRecord, Compilation compilation) =>
            new(TypesIn(workRecord.ContainingAssembly.GlobalNamespace)
                    .Concat(TypesIn(compilation.Assembly.GlobalNamespace))
                    .Where(type => type.TypeKind == TypeKind.Class && type.AllInterfaces.Contains(workRecord, SymbolEqualityComparer.Default))
                    .SelectMany(type => type.AllInterfaces)
                    .Where(contract => contract.GetMembers().OfType<IPropertySymbol>().Any(property => property.SetMethod is not null))
                    .Select(contract => contract.OriginalDefinition),
                SymbolEqualityComparer.Default);

        private static IEnumerable<INamedTypeSymbol> TypesIn(INamespaceSymbol space) =>
            space.GetTypeMembers().Concat(space.GetNamespaceMembers().SelectMany(TypesIn));
    }
}
