using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Finds the tasks the caller may read and checks whether they may change them.</summary>
internal interface ITaskAccess
{
    /// <summary>The task with <paramref name="taskId" /> and its project, tracked; refuses with <see cref="Refusal.UnknownTask" /> unless the caller may read it.</summary>
    Task<TaskItem> RequireReadAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Refuses with <see cref="Refusal.UnknownTask" /> unless the caller may read every one of the distinct <paramref name="taskIds" />.</summary>
    Task RequireReadAllAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);

    /// <summary>As <see cref="RequireReadAsync" />, then refuses with <see cref="Refusal.ProjectChangeNotAllowed" /> unless <see cref="CanChangeAsync" />.</summary>
    Task<TaskItem> FindForChangeAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Whether the caller may change <paramref name="task" />: they work on the owning team's projects, are its assignee, or lead or dispatch its assignee team.</summary>
    Task<bool> CanChangeAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>
    ///     Refuses with <see cref="Refusal.ClosedTaskDatesNotChanged" /> when <paramref name="task" /> is closed, or with <see cref="Refusal.DueDateNotAllowed" />
    ///     when the caller may not change its dates.
    /// </summary>
    Task RequireMayChangeDatesAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>As <see cref="RequireMayChangeDatesAsync" /> for each of the tasks with <paramref name="taskIds" />, in the same queries however many there are; also refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task RequireMayChangeDatesOfAllAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);

    /// <summary>
    ///     What the caller may do to the dates of each open task among <paramref name="tasks" />, which they may read, by the rule of
    ///     <see cref="RequireMayChangeDatesAsync" />, as shown in the project with <paramref name="projectId" />, or in none.
    /// </summary>
    Task<IReadOnlyList<TaskDateRights>> ReadDateRightsAsync(IQueryable<TaskItem> tasks, long? projectId, CancellationToken cancellationToken);

    /// <summary>The ids of the <paramref name="tasks" /> the caller may change, as <see cref="CanChangeAsync" /> says.</summary>
    Task<IReadOnlySet<long>> FindChangeableAsync(IQueryable<TaskItem> tasks, CancellationToken cancellationToken);

    /// <summary>Those of <paramref name="pairs" /> the caller may link, in the same order: they may read both tasks and change either.</summary>
    Task<IReadOnlyList<TaskPair>> FindLinkableAsync(IReadOnlyCollection<TaskPair> pairs, CancellationToken cancellationToken);
}
