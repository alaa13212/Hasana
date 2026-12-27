using Hasana.Application.People;
using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Reads the parts of a task that are kept beside it, as a task's pane shows them.</summary>
internal interface ITaskFacets
{
    /// <summary>The projects the task lives in that the caller may read, a subtask also where the tasks above it do, ordered by name.</summary>
    Task<IReadOnlyList<TaskHomeView>> ReadHomesAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>As <see cref="ReadHomesAsync" />, with the sections of each project the caller may move the task in.</summary>
    Task<IReadOnlyList<TaskHomeView>> ReadHomesWithSectionsAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>The tags on the task that a project of <paramref name="homes" /> lists, ordered by name.</summary>
    Task<IReadOnlyList<TagSummary>> ReadTagsAsync(long taskId, IReadOnlyList<TaskHomeView> homes, CancellationToken cancellationToken);

    /// <summary>The people following the task, ordered by name.</summary>
    Task<IReadOnlyList<PersonSummary>> ReadFollowersAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>The fields on the lists of <paramref name="homes" />, project by project in list order, with the task's value for each.</summary>
    Task<IReadOnlyList<TaskFieldView>> ReadFieldsAsync(long taskId, IReadOnlyList<TaskHomeView> homes, CancellationToken cancellationToken);

    /// <summary>The tasks the task waits on and those waiting on it, open ones first, then those the caller may read by name; a task the caller may not read is shown by whether it is open; <paramref name="canChange" /> lets the caller remove those they read.</summary>
    Task<TaskDependencies> ReadDependenciesAsync(long taskId, bool canChange, CancellationToken cancellationToken);
}
