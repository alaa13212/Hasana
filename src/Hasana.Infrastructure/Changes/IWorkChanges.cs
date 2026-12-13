using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore.Query;

namespace Hasana.Infrastructure.Changes;

/// <summary>The one way a task or project is changed.</summary>
/// <remarks>
///     A change holds its row, reads it fresh, checks the caller's right, runs the decision it is given and saves, in one
///     transaction that is run again while another change wins the race. The decision saves nothing itself.
/// </remarks>
internal interface IWorkChanges
{
    /// <summary>Changes a task the caller may change; refuses with <see cref="Refusal.UnknownTask" /> or <see cref="Refusal.ProjectChangeNotAllowed" />.</summary>
    Task ChangeTaskAsync(long taskId, Func<TaskItem, Task> decide, CancellationToken cancellationToken);

    /// <summary>Changes a task the caller may read, for a decision that checks its own right; refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task ChangeTaskAsReaderAsync(long taskId, Func<TaskItem, Task> decide, CancellationToken cancellationToken);

    /// <summary>Changes what belongs to several tasks, holding all of them, for a decision that reads them and checks the caller's rights.</summary>
    Task ChangeTasksAsync(long[] taskIds, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>Changes a project the caller works on; refuses with <see cref="Refusal.UnknownProject" /> or <see cref="Refusal.ProjectChangeNotAllowed" />.</summary>
    Task ChangeProjectAsync(long projectId, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>Changes a project the caller may read, for a decision that checks its own right; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task ChangeProjectAsReaderAsync(long projectId, Func<Project, Task> decide, CancellationToken cancellationToken);

    /// <summary>Saves a new project with what was added to it.</summary>
    Task AddProjectAsync(Project project, CancellationToken cancellationToken);

    /// <summary>Saves what the open change has made so far, for a decision that needs it saved before it goes on.</summary>
    Task SaveSoFarAsync(CancellationToken cancellationToken);

    /// <summary>Updates rows in bulk within the open change.</summary>
    Task UpdateInBulkAsync<T>(IQueryable<T> rows, Action<UpdateSettersBuilder<T>> set, CancellationToken cancellationToken) where T : class;

    /// <summary>Deletes rows in bulk within the open change.</summary>
    Task DeleteInBulkAsync<T>(IQueryable<T> rows, CancellationToken cancellationToken) where T : class;
}
