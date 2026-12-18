using System.Linq.Expressions;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Filtering;

/// <summary>The conditions the domain works out, not a column of the task.</summary>
internal interface IComputedFilters
{
    /// <summary>The tasks whose next move is one of <paramref name="personIds" />'.</summary>
    Task<Expression<Func<TaskItem, bool>>> WhoMustActAsync(IReadOnlyList<long> personIds, CancellationToken cancellationToken);

    /// <summary>The tasks whose Work review stands as one of <paramref name="states" />.</summary>
    Task<Expression<Func<TaskItem, bool>>> ReviewStateAsync(IReadOnlyList<string> states, FilterRun run, CancellationToken cancellationToken);

    /// <summary>The open tasks whose current round holds an Approve that went stale and does not count.</summary>
    Task<Expression<Func<TaskItem, bool>>> StaleApprovalsAsync(FilterRun run, CancellationToken cancellationToken);

    /// <summary>The tasks whose rounds or waited days pass <paramref name="test" />.</summary>
    Task<Expression<Func<TaskItem, bool>>> CountAsync(CountTest test, FilterRun run, CancellationToken cancellationToken);
}
