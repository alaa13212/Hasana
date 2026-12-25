using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Rules;

/// <summary>Keeps, with the save to come, what things that Rules name were called before they are removed for good.</summary>
internal interface IRuleGoneNames
{
    /// <summary>Keeps the names of those of <paramref name="sections" /> that a Rule names.</summary>
    Task KeepSectionsAsync(IReadOnlyCollection<Section> sections, CancellationToken cancellationToken);

    /// <summary>Keeps the names of those of the tasks with <paramref name="taskIds" /> that a Rule names.</summary>
    Task KeepTasksAsync(long[] taskIds, CancellationToken cancellationToken);

    /// <summary>
    ///     Keeps the names of the project with <paramref name="projectId" /> and of its Forms, those that a Rule names, and who could read it, if any name of the project or of what was in it is kept. Its own Rules
    ///     and tasks have to be removed first; names that only those Rules needed go.
    /// </summary>
    Task KeepProjectAsync(long projectId, CancellationToken cancellationToken);
}
