using System.Linq.Expressions;
using Hasana.Application.Filtering;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Filtering;

/// <summary>The conditions the domain works out, not a column of the task.</summary>
internal interface IComputedFilters
{
    /// <summary>The tasks whose next move is one of <paramref name="personIds" />.</summary>
    Task<Expression<Func<TaskItem, bool>>> WhoMustActAsync(IReadOnlyList<long> personIds, CancellationToken cancellationToken);

    /// <summary>The tasks whose Work review stands as one of those <paramref name="condition" /> names.</summary>
    Expression<Func<TaskItem, bool>> ReviewStates(FilterCondition condition);

    /// <summary>The tasks whose Expected deliverables came to one of the outcomes <paramref name="condition" /> names, closed tasks among them.</summary>
    Expression<Func<TaskItem, bool>> ExpectedOutcomes(FilterCondition condition);

    /// <summary>The open tasks whose current round holds an Approve that went stale and does not count.</summary>
    Expression<Func<TaskItem, bool>> StaleApprovals();

    /// <summary>The number of the latest round of any review or decision of a task, 0 without one.</summary>
    Expression<Func<TaskItem, int>> LatestRound();

    /// <summary>The working days a task's Due date stood paused, all pauses together.</summary>
    Expression<Func<TaskItem, int>> WaitedDays(FilterRun run);
}
