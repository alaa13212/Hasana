using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Rules;

/// <summary>Starts the Rules that wait for a day counted from a date of a task, once for each task and date.</summary>
internal interface IRuleDates
{
    /// <summary>What the running Rules wait for, each timing once.</summary>
    Task<IReadOnlyList<RuleTiming>> ReadTimingsAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     A query of the ids of the open tasks whose day for <paramref name="timing" /> is one of <paramref name="days" />, and that a running Rule of that timing has not started
    ///     for or led to. A Due date counts for nothing while it is paused.
    /// </summary>
    Task<IQueryable<long>> QueryTasksWaitingAsync(RuleTiming timing, DaysToStart days, CancellationToken cancellationToken);

    /// <summary>
    ///     Starts every Rule whose day for the task with <paramref name="taskId" /> is one of <paramref name="days" />. A day before today counts only when, by its end, the
    ///     Rule ran and the task was open, listed by its project or on its person's My Tasks, and had the date.
    /// </summary>
    Task StartAsync(long taskId, DaysToStart days, CancellationToken cancellationToken);

    /// <summary>
    ///     Notes, within the open change, that the Rules that led to it led to those of <paramref name="dates" /> that <paramref name="tasks" />, saved already, have now, so that
    ///     none of them starts for one. Nothing for a change no Rule makes.
    /// </summary>
    Task NoteCausesAsync(IReadOnlyCollection<TaskItem> tasks, IReadOnlyCollection<RuleDate> dates, CancellationToken cancellationToken);

    /// <summary>Makes <paramref name="change" /> to the task with <paramref name="taskId" />, and notes the causes of the dates it changed as <see cref="NoteCausesAsync" /> does.</summary>
    Task ChangeNotingCausesAsync(long taskId, Func<Task> change, CancellationToken cancellationToken);
}
