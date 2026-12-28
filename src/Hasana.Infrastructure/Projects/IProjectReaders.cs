using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Hasana.Infrastructure.Projects;

/// <summary>Answers which people may read a project.</summary>
internal interface IProjectReaders
{
    /// <summary>Of the people with <paramref name="personIds" />, the ids of those who are active and may read <paramref name="project" />, as the open change leaves them, what it has not saved yet included once <see cref="ChangeTracker.DetectChanges" /> has found it.</summary>
    Task<IReadOnlySet<long>> AmongAsync(Project project, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken);

    /// <summary>Every active person who may read <paramref name="project" />, as saved.</summary>
    Task<IReadOnlyList<Person>> AllAsync(Project project, CancellationToken cancellationToken);

    /// <summary>Who may read what among <paramref name="request" />, as the open change leaves them, what it has not saved yet included once <see cref="ChangeTracker.DetectChanges" /> has found it; in the same queries however many are asked for.</summary>
    Task<ProjectReadings> ReadChangedAsync(ReadingRequest request, CancellationToken cancellationToken);

    /// <summary>Who may read what among <paramref name="request" />, as saved; in the same queries however many are asked for.</summary>
    Task<ProjectReadings> ReadSavedAsync(ReadingRequest request, CancellationToken cancellationToken);
}
