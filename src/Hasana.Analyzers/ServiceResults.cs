using Hasana.Analyzers.Extensions;
using Microsoft.CodeAnalysis;

namespace Hasana.Analyzers;

/// <summary>
///     The records that the application's remote services return, themselves or inside another type, and never take as input, when they hold an
///     item's id or a construction may leave out one of their values. Only records declared in the assembly of the service count, not the value
///     objects of a layer below.
/// </summary>
internal sealed class ServiceResults
{
    private const string REMOTE_SERVICE = "Hasana.RemoteService.RemoteServiceAttribute";

    private const string ID = "Id";

    private readonly HashSet<ITypeSymbol> _returned = new(SymbolEqualityComparer.Default);
    private readonly HashSet<ITypeSymbol> _taken = new(SymbolEqualityComparer.Default);

    private ServiceResults()
    {
    }

    /// <summary>The results of the remote services the compilation declares or references.</summary>
    public static ServiceResults In(Compilation compilation)
    {
        ServiceResults results = new();
        if (compilation.GetTypeByMetadataName(REMOTE_SERVICE) is not { } attribute)
            return results;

        foreach (INamedTypeSymbol service in AssembliesUsing(compilation, attribute.ContainingAssembly).SelectMany(assembly => assembly.GlobalNamespace.AllTypes()))
        {
            if (service.TypeKind == TypeKind.Interface && service.GetAttributes().Any(mark => SymbolEqualityComparer.Default.Equals(mark.AttributeClass, attribute)))
                results.Read(service);
        }

        return results;
    }

    /// <summary>Whether services return the record and never take it, and it holds an item's id or a value that its construction may leave out.</summary>
    public bool Contains(INamedTypeSymbol record) =>
        IsResult(record) && (HasId(record) || record.OriginalDefinition.HasOptionalValue());

    /// <summary>Whether services return the record and never take it.</summary>
    public bool IsResult(INamedTypeSymbol record) =>
        _returned.Contains(record.OriginalDefinition) && !_taken.Contains(record.OriginalDefinition);

    private static bool HasId(INamedTypeSymbol record)
    {
        for (INamedTypeSymbol? type = record; type is not null; type = type.BaseType)
        {
            if (type.GetMembers(ID).OfType<IPropertySymbol>().Any(property => property is { DeclaredAccessibility: Accessibility.Public, IsStatic: false }))
                return true;
        }

        return false;
    }

    private static IEnumerable<IAssemblySymbol> AssembliesUsing(Compilation compilation, IAssemblySymbol library) =>
        compilation.SourceModule.ReferencedAssemblySymbols
            .Where(assembly => SymbolEqualityComparer.Default.Equals(assembly, library) || assembly.Modules.Any(module => module.ReferencedAssemblies.Contains(library.Identity)))
            .Append(compilation.Assembly);

    private void Read(INamedTypeSymbol service)
    {
        foreach (IMethodSymbol method in service.GetMembers().OfType<IMethodSymbol>())
        {
            Collect(method.ReturnType, service.ContainingAssembly, _returned);
            foreach (IParameterSymbol parameter in method.Parameters)
                Collect(parameter.Type, service.ContainingAssembly, _taken);
        }
    }

    /// <summary>Adds the type and every type its public properties, base types and type arguments hold, as far as <paramref name="contracts" /> declares them.</summary>
    private static void Collect(ITypeSymbol root, IAssemblySymbol contracts, HashSet<ITypeSymbol> found)
    {
        Stack<ITypeSymbol> open = new([root]);
        while (open.Count > 0)
        {
            ITypeSymbol type = open.Pop();
            if (type is IArrayTypeSymbol array)
                open.Push(array.ElementType);

            if (type is not INamedTypeSymbol named)
                continue;

            foreach (ITypeSymbol argument in named.TypeArguments)
                open.Push(argument);

            if (!SymbolEqualityComparer.Default.Equals(named.ContainingAssembly, contracts) || !found.Add(named.OriginalDefinition))
                continue;

            if (named.BaseType is { } parent)
                open.Push(parent);

            foreach (IPropertySymbol property in named.OriginalDefinition.GetMembers().OfType<IPropertySymbol>())
            {
                if (property is { DeclaredAccessibility: Accessibility.Public, IsStatic: false })
                    open.Push(property.Type);
            }
        }
    }
}
