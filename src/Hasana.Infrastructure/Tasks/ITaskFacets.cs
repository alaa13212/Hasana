using Hasana.Application.People;
using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Reads the parts of a task that are kept beside it, as a task's pane shows them.</summary>
internal interface ITaskFacets
{
    /// <summary>The projects the task lives in that the caller may read, a subtask also where the tasks above it do, ordered by name.</summary>
    Task<IReadOnlyList<TaskHomeView>> ReadHomesAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>The tags on the task that a project of <paramref name="homes" /> lists, ordered by name.</summary>
    Task<IReadOnlyList<TagSummary>> ReadTagsAsync(long taskId, IReadOnlyList<TaskHomeView> homes, CancellationToken cancellationToken);

    /// <summary>The people following the task, ordered by name.</summary>
    Task<IReadOnlyList<PersonSummary>> ReadFollowersAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>The fields on the lists of <paramref name="homes" />, project by project in list order, with the task's value for each.</summary>
    Task<IReadOnlyList<TaskFieldView>> ReadFieldsAsync(long taskId, IReadOnlyList<TaskHomeView> homes, CancellationToken cancellationToken);
}
