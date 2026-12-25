using Microsoft.CodeAnalysis;

namespace Hasana.Analyzers.Extensions;

/// <summary>Queries on symbols shared by the analyzers.</summary>
internal static class SymbolExtensions
{
    private const string COMPILER_GENERATED = "CompilerGeneratedAttribute";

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

    /// <summary>Whether the type is a record or a record struct, of a compiled assembly too.</summary>
    public static bool IsRecordType(this INamedTypeSymbol type) =>
        type.IsRecord
        || type.TypeKind == TypeKind.Struct
        && type.GetMembers(WellKnownMemberNames.EqualityOperatorName).Any(member => member.GetAttributes().Any(mark => mark.AttributeClass?.Name == COMPILER_GENERATED));

    /// <summary>
    ///     Whether an object made through the type's own constructors may leave out one of its values: a constructor's parameter with a default, or a settable
    ///     property that is neither <c>required</c> nor a parameter of every constructor.
    /// </summary>
    public static bool HasOptionalValue(this INamedTypeSymbol type) =>
        type.OwnConstructors().SelectMany(constructor => constructor.Parameters).Any(parameter => parameter.IsOptional)
        || type.WithBaseTypes().Any(declaring => declaring.GetMembers().OfType<IPropertySymbol>().Any(property => property.IsOptional()));

    /// <summary>
    ///     Whether the constructor is the one every struct has, of a type whose own constructors take its values: an object made through it
    ///     may leave them out.
    /// </summary>
    public static bool IsSkippingOwnConstructors(this IMethodSymbol constructor) =>
        constructor.IsImplicitOfStruct() && constructor.ContainingType.OwnConstructors().Any(own => !own.Parameters.IsEmpty);

    /// <summary>The types the namespace and those inside it hold, without nested types.</summary>
    public static IEnumerable<INamedTypeSymbol> AllTypes(this INamespaceSymbol space) =>
        space.GetTypeMembers().Concat(space.GetNamespaceMembers().SelectMany(AllTypes));

    /// <summary>Whether the type is bool or bool?.</summary>
    public static bool IsBoolean(this ITypeSymbol? type) =>
        type is not null
        && (type.SpecialType == SpecialType.System_Boolean
            || type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            && nullable.TypeArguments[0].SpecialType == SpecialType.System_Boolean);

    /// <summary>The type, then its base types from the nearest.</summary>
    private static IEnumerable<INamedTypeSymbol> WithBaseTypes(this INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
            yield return current;
    }

    /// <summary>The constructors that other types can call, without the one that copies and the one every struct has.</summary>
    private static IEnumerable<IMethodSymbol> OwnConstructors(this INamedTypeSymbol type) =>
        type.InstanceConstructors.Where(constructor =>
            constructor.DeclaredAccessibility != Accessibility.Private
            && !(constructor.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(constructor.Parameters[0].Type, type))
            && !constructor.IsImplicitOfStruct());

    /// <summary>Whether the constructor is the one without parameters that every struct has.</summary>
    private static bool IsImplicitOfStruct(this IMethodSymbol constructor) =>
        constructor.ContainingType.TypeKind == TypeKind.Struct && constructor.IsImplicitlyDeclared && constructor.Parameters.IsEmpty;

    private static bool IsOptional(this IPropertySymbol property)
    {
        if (property is { IsStatic: true } or { IsRequired: true } or { IsIndexer: true } or not { SetMethod.DeclaredAccessibility: not Accessibility.Private })
            return false;

        IMethodSymbol[] constructors = property.ContainingType.OwnConstructors().ToArray();
        return constructors.Length == 0 || !constructors.All(constructor => constructor.Parameters.Any(parameter => parameter.Name == property.Name && !parameter.IsOptional));
    }
}
