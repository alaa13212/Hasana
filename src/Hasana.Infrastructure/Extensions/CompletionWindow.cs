using System.Linq.Expressions;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Which tasks a completion window starting at <c>since</c> keeps.</summary>
internal static class CompletionWindow
{
    /// <summary>The tasks closed at <paramref name="since" /> or later.</summary>
    public static Expression<Func<TaskItem, bool>> ClosedSince(DateTimeOffset since) => task => task.ClosedAt >= since;

    /// <summary>The open tasks and those <see cref="ClosedSince" /> gives.</summary>
    public static Expression<Func<TaskItem, bool>> OpenOrClosedSince(DateTimeOffset since) => task => task.ClosedAt == null || task.ClosedAt >= since;
}
