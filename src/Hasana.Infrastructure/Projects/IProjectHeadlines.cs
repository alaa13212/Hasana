using Hasana.Application.Projects;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Counts what projects report at a glance.</summary>
internal interface IProjectHeadlines
{
    /// <summary>Each of <paramref name="projects" />, with its team, beside its headline, in the order <paramref name="projects" /> gives.</summary>
    Task<IReadOnlyList<HeadlinedProject>> ReadAsync(IQueryable<Project> projects, CancellationToken cancellationToken);

    /// <summary>The tally of each of the projects with <paramref name="projectIds" />, by its id.</summary>
    Task<IReadOnlyDictionary<long, ProjectTally>> ReadTalliesAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken);
}

/// <summary>A project, with its team loaded, and what it reports at a glance.</summary>
internal sealed record HeadlinedProject(Project Project, ProjectHeadline Headline);
