using System.Linq.Expressions;
using System.Reflection;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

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

    /// <summary>The place after the last task of the section <paramref name="sectionId" /> of the project <paramref name="projectId" />, counting from 1; null for tasks in no section.</summary>
    public static async Task<int> NextPositionAsync(this IQueryable<TaskHome> homes, long projectId, long? sectionId, CancellationToken cancellationToken) =>
        (await homes.Where(home => home.ProjectId == projectId && home.SectionId == sectionId).MaxAsync(home => (int?)home.Position, cancellationToken) ?? 0) + 1;
}
