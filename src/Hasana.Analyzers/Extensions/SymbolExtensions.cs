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

    /// <summary>Whether <paramref name="baseType" /> is a base class of the type, at any depth.</summary>
    public static bool DerivesFrom(this ITypeSymbol type, INamedTypeSymbol? baseType)
    {
        for (INamedTypeSymbol? current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, baseType))
                return true;
        }

        return false;
    }

    /// <summary>The type the symbol is or sits in that no other type holds.</summary>
    public static INamedTypeSymbol OutermostType(this ISymbol symbol)
    {
        INamedTypeSymbol type = symbol as INamedTypeSymbol ?? symbol.ContainingType;
        while (type.ContainingType is { } outer)
            type = outer;

        return type;
    }

    /// <summary>Whether the type is bool or bool?.</summary>
    public static bool IsBoolean(this ITypeSymbol? type) =>
        type is not null
        && (type.SpecialType == SpecialType.System_Boolean
            || type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            && nullable.TypeArguments[0].SpecialType == SpecialType.System_Boolean);
}
