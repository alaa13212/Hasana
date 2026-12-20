using Hasana.Domain.People;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Answers which people may read a project, as the open change leaves them, what it has not saved yet included.</summary>
internal interface IProjectReaders
{
    /// <summary>Of the people with <paramref name="personIds" />, the ids of those who are active and may read <paramref name="project" />.</summary>
    Task<IReadOnlySet<long>> AmongAsync(Project project, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken);

    /// <summary>Every active person who may read <paramref name="project" />, as saved.</summary>
    Task<IReadOnlyList<Person>> AllAsync(Project project, CancellationToken cancellationToken);
}
