using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Hasana.Infrastructure.Database;

/// <summary>Lambda-free value comparers for one-dimensional array and list properties.</summary>
internal static class CollectionValueComparers
{
    private static readonly MethodInfo FOR_ARRAY = typeof(CollectionValueComparers).GetMethod(nameof(ForArray), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo FOR_LIST = typeof(CollectionValueComparers).GetMethod(nameof(ForList), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>Sets a value comparer without nested lambdas on every array and list property in <paramref name="modelBuilder" />.</summary>
    public static void Apply(ModelBuilder modelBuilder)
    {
        foreach (IMutableEntityType entity in modelBuilder.Model.GetEntityTypes())
        {
            foreach (IMutableProperty property in entity.GetProperties())
            {
                if (ComparerFor(property.ClrType) is { } comparer)
                    property.SetValueComparer(comparer);
            }
        }
    }

    private static ValueComparer? ComparerFor(Type type)
    {
        if (type.IsArray && type.GetArrayRank() == 1 && type.GetElementType() is { } element)
            return (ValueComparer)FOR_ARRAY.MakeGenericMethod(element).Invoke(null, null)!;

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
            return (ValueComparer)FOR_LIST.MakeGenericMethod(type.GetGenericArguments()[0]).Invoke(null, null)!;

        return null;
    }

    private static ValueComparer<T[]> ForArray<T>() => new(
        (left, right) => AreArraysEqual(left, right),
        value => HashArray(value),
        value => SnapshotArray(value));

    private static ValueComparer<List<T>> ForList<T>() => new(
        (left, right) => AreListsEqual(left, right),
        value => HashList(value),
        value => new List<T>(value));

    private static bool AreArraysEqual<T>(T[]? left, T[]? right)
    {
        if (ReferenceEquals(left, right))
            return true;

        if (left is null || right is null || left.Length != right.Length)
            return false;

        return MemoryExtensions.SequenceEqual(left.AsSpan(), right.AsSpan(), comparer: null);
    }

    private static int HashArray<T>(T[] value)
    {
        HashCode hash = new();
        foreach (T item in value)
            hash.Add(item);

        return hash.ToHashCode();
    }

    private static T[] SnapshotArray<T>(T[] value) => value.Length == 0 ? [] : (T[])value.Clone();

    private static bool AreListsEqual<T>(List<T>? left, List<T>? right)
    {
        if (ReferenceEquals(left, right))
            return true;

        if (left is null || right is null || left.Count != right.Count)
            return false;

        return MemoryExtensions.SequenceEqual(CollectionsMarshal.AsSpan(left), CollectionsMarshal.AsSpan(right), comparer: null);
    }

    private static int HashList<T>(List<T> value)
    {
        HashCode hash = new();
        foreach (T item in value)
            hash.Add(item);

        return hash.ToHashCode();
    }
}
