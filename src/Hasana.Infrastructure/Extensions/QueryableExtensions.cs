using System.Linq.Expressions;
using System.Reflection;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for queries the database runs.</summary>
internal static class QueryableExtensions
{
    private static readonly MethodInfo TO_LOWER = typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!;

    /// <summary>The items whose <paramref name="name" /> is <paramref name="value" />, ignoring case.</summary>
    public static IQueryable<T> WhereNameIs<T>(this IQueryable<T> source, Expression<Func<T, string>> name, string value)
    {
        string lowered = value.ToLowerInvariant();
        Expression<Func<string>> loweredValue = () => lowered;
        Expression same = Expression.Equal(Expression.Call(name.Body, TO_LOWER), loweredValue.Body);
        return source.Where(Expression.Lambda<Func<T, bool>>(same, name.Parameters));
    }
}
