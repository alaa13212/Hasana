using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Changes;

/// <summary>The one way a task, a project or a Private note is changed.</summary>
/// <remarks>
///     A decision saves nothing itself, and may run more than once. Rows are held in one order: teams before projects, projects before tasks, tasks by
///     id, then the person who keeps the Private notes.
/// </remarks>
internal interface IWorkChanges
{
    /// <summary>Changes a task the caller may change; refuses with <see cref="Refusal.UnknownTask" /> or <see cref="Refusal.ProjectChangeNotAllowed" />.</summary>
    Task ChangeTaskAsync(long taskId, Func<TaskItem, Task> decide, CancellationToken cancellationToken);

    /// <summary>Changes a task the caller may read, for a decision that checks its own right; refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task ChangeTaskAsReaderAsync(long taskId, Func<TaskItem, Task> decide, CancellationToken cancellationToken);

    /// <summary>
    ///     As <see cref="ChangeTaskAsync" />, holding the tasks above it too.
    /// </summary>
    Task ChangeTaskUnderParentsAsync(long taskId, Func<TaskItem, Task> decide, CancellationToken cancellationToken);

    /// <summary>As <see cref="ChangeTaskAsReaderAsync" />, holding the tasks above it too.</summary>
    Task ChangeTaskUnderParentsAsReaderAsync(long taskId, Func<TaskItem, Task> decide, CancellationToken cancellationToken);

    /// <summary>As <see cref="ChangeTaskAsReaderAsync" />, holding the project too, for a decision about the task's place in it.</summary>
    Task ChangeTaskHomeAsync(HomeKey home, Func<TaskItem, Task> decide, CancellationToken cancellationToken);

    /// <summary>Changes what belongs to several tasks, holding all of them, for a decision that reads them and checks the caller's rights.</summary>
    Task ChangeTasksAsync(long[] taskIds, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>Changes what belongs to several projects, holding them and every task they own or list, for a decision that reads them and checks the caller's rights.</summary>
    Task ChangeProjectsAsync(long[] projectIds, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes a project's own columns or what hangs off it, a new task included but none of the tasks it has, holding only the project. The decision reads the project and,
    ///     when a person makes it, checks the caller's rights.
    /// </summary>
    Task ChangeOnProjectAsync(long projectId, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>As <see cref="ChangeOnProjectAsync" />, holding several projects and none of the tasks they have.</summary>
    Task ChangeOnProjectsAsync(long[] projectIds, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>Changes what hangs off a team, holding it and the projects of <paramref name="hold" /> and none of the tasks they have, for a decision that checks the caller's rights.</summary>
    Task ChangeOnTeamAsync(TeamHold hold, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes whether the team with <paramref name="teamId" /> takes work, and what names it, holding it, for a decision that checks the caller's rights and what the
    ///     team has.
    /// </summary>
    Task ChangeTeamStandingAsync(long teamId, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>Changes a project the caller works on; refuses with <see cref="Refusal.UnknownProject" /> or <see cref="Refusal.ProjectChangeNotAllowed" />.</summary>
    Task ChangeProjectAsync(long projectId, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>Changes a project the caller may read, for a decision that checks its own right; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task ChangeProjectAsReaderAsync(long projectId, Func<Project, Task> decide, CancellationToken cancellationToken);

    /// <summary>Changes the Private notes of the person with <paramref name="personId" />, the files on them or the person's own Rules, or what those do, holding that person.</summary>
    Task ChangeOfPersonAsync(long personId, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>Saves a new project with what was added to it.</summary>
    Task AddProjectAsync(Project project, CancellationToken cancellationToken);

    /// <summary>Runs <paramref name="steps" />, each a change of a service that joins one transaction, so a refusal in any leaves nothing of the others.</summary>
    Task ChangeTogetherAsync(Func<Task> steps, CancellationToken cancellationToken);

    /// <summary>As <see cref="ChangeTogetherAsync(Func{Task}, CancellationToken)" />, failing once a row or lock stays held by another change for longer than <paramref name="maxWait" />.</summary>
    Task ChangeTogetherAsync(TimeSpan maxWait, Func<Task> steps, CancellationToken cancellationToken);

    /// <summary>Saves what the open change has made so far, for a decision that needs it saved before it goes on.</summary>
    Task SaveSoFarAsync(CancellationToken cancellationToken);

    /// <summary>Updates rows in bulk within the open change, publishing live updates for its targets when it commits.</summary>
    Task UpdateInBulkAsync<T>(BulkUpdate<T> update, CancellationToken cancellationToken) where T : class;

    /// <summary>Deletes rows in bulk within the open change, publishing live updates for <paramref name="items" /> when it commits.</summary>
    Task DeleteInBulkAsync<T>(IQueryable<T> rows, IReadOnlyList<LiveItem> items, CancellationToken cancellationToken) where T : class;
}
