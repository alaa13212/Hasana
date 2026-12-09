using Microsoft.CodeAnalysis;

namespace Hasana.Analyzers.Extensions;

/// <summary>Queries on symbols shared by the analyzers.</summary>
internal static class SymbolExtensions
{
    /// <summary>Whether the symbol's name is set by a base member or an interface it implements.</summary>
    public static bool IsInherited(this ISymbol symbol)
    {
        if (symbol.IsOverride || symbol.IsExtern)
            return true;

        if (symbol is IMethodSymbol { ExplicitInterfaceImplementations.Length: > 0 } or IPropertySymbol { ExplicitInterfaceImplementations.Length: > 0 })
            return true;

        INamedTypeSymbol? type = symbol.ContainingType;
        if (type is null)
            return false;

        foreach (INamedTypeSymbol contract in type.AllInterfaces)
        {
            foreach (ISymbol member in contract.GetMembers(symbol.Name))
            {
                if (SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(member), symbol))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Whether the type is bool or bool?.</summary>
    public static bool IsBoolean(this ITypeSymbol? type) =>
        type is not null
        && (type.SpecialType == SpecialType.System_Boolean
            || type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            && nullable.TypeArguments[0].SpecialType == SpecialType.System_Boolean);
}
