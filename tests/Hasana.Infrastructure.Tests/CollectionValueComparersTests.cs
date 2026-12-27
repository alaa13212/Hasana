using System.Linq.Expressions;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Hasana.Infrastructure.Tests;

/// <summary>The value comparers on collection properties of <see cref="HasanaDbContext" />.</summary>
public sealed class CollectionValueComparersTests
{
    [Fact]
    public void No_property_value_comparer_holds_a_nested_lambda()
    {
        DbContextOptionsBuilder<HasanaDbContext> builder = new();
        HasanaDatabase.Configure(builder, "Host=localhost");
        using HasanaDbContext db = new(builder.Options);

        List<string> offending = [];
        foreach (IEntityType entity in db.Model.GetEntityTypes())
        {
            foreach (IProperty property in entity.GetProperties())
            {
                ValueComparer comparer = property.GetValueComparer();
                if (HasNestedLambda(comparer.EqualsExpression) || HasNestedLambda(comparer.HashCodeExpression) || HasNestedLambda(comparer.SnapshotExpression))
                    offending.Add($"{entity.Name}.{property.Name}");
            }
        }

        Assert.Empty(offending);
    }

    [Fact]
    public void Array_and_list_comparers_compare_by_sequence_and_snapshot_independently()
    {
        DbContextOptionsBuilder<HasanaDbContext> builder = new();
        HasanaDatabase.Configure(builder, "Host=localhost");
        using HasanaDbContext db = new(builder.Options);

        IProperty arrayProperty = db.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties()).First(property => property.ClrType == typeof(long[]));
        ValueComparer arrayComparer = arrayProperty.GetValueComparer();
        long[] originalArray = [1, 2, 3];
        long[] clonedArray = (long[])arrayComparer.Snapshot(originalArray)!;
        Assert.True(arrayComparer.Equals(originalArray, clonedArray));
        Assert.Equal(arrayComparer.GetHashCode(originalArray), arrayComparer.GetHashCode(clonedArray));
        clonedArray[0] = 99;
        Assert.False(arrayComparer.Equals(originalArray, clonedArray));

        IProperty listProperty = db.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties()).First(property => property.ClrType == typeof(List<string>));
        ValueComparer listComparer = listProperty.GetValueComparer();
        List<string> originalList = ["a", "b"];
        List<string> clonedList = (List<string>)listComparer.Snapshot(originalList)!;
        Assert.True(listComparer.Equals(originalList, clonedList));
        Assert.Equal(listComparer.GetHashCode(originalList), listComparer.GetHashCode(clonedList));
        clonedList.Add("c");
        Assert.False(listComparer.Equals(originalList, clonedList));
    }

    private static bool HasNestedLambda(LambdaExpression expression)
    {
        NestedLambdaFinder finder = new();
        finder.Visit(expression.Body);
        return finder.HasFound;
    }

    private sealed class NestedLambdaFinder : ExpressionVisitor
    {
        public bool HasFound { get; private set; }

        protected override Expression VisitLambda<T>(Expression<T> node)
        {
            HasFound = true;
            return node;
        }
    }
}
