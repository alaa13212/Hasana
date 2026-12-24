namespace Hasana.Infrastructure.Rules;

/// <summary>Starts the Rules that wait for a day counted from a date of a task, once for each task and date.</summary>
internal interface IRuleDates
{
    /// <summary>What the running Rules wait for, each timing once.</summary>
    Task<IReadOnlyList<RuleTiming>> ReadTimingsAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     The ids of the open tasks whose day for <paramref name="timing" /> is one of <paramref name="days" />, and that a running Rule of that timing has not started
    ///     for. A Due date counts for nothing while it is paused.
    /// </summary>
    IQueryable<long> TasksWaiting(RuleTiming timing, DaysToStart days);

    /// <summary>
    ///     Starts every Rule whose day for the task with <paramref name="taskId" /> is one of <paramref name="days" />. A day before today counts only when, by its end, the
    ///     Rule ran and the task was open, listed by its project and had the date.
    /// </summary>
    Task StartAsync(long taskId, DaysToStart days, CancellationToken cancellationToken);
}
