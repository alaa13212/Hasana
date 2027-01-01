using System.Linq.Expressions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Projects;

/// <summary>The completion filter of a project's List, chosen or the default, and the days back that count as recently completed.</summary>
/// <param name="OwnWindowDays">The Backlog completion window; null where neither the filter nor the query uses a window.</param>
/// <param name="Since">When completed work counts from.</param>
internal sealed record ListCompletion(TaskFilter Filter, int WindowDays, int? OwnWindowDays, DateTimeOffset Since)
{
    /// <summary>The tasks that <paramref name="applied" /> shows; null for every task.</summary>
    public Expression<Func<TaskItem, bool>>? ShownBy(TaskFilter applied) => applied switch
    {
        TaskFilter.Incomplete => task => task.ClosedAt == null,
        TaskFilter.OpenAndRecentlyClosed => CompletionWindow.OpenOrClosedSince(Since),
        TaskFilter.CompletedOnly => CompletionWindow.ClosedSince(Since),
        _ => null,
    };
}
