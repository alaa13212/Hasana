using Hasana.Application.Projects;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reads the status of projects, and which open, unarchived Delivery projects owe a Status update that is due today or late.</summary>
internal interface IStatusOwings
{
    /// <summary>What the Status updates of each of the projects with <paramref name="projectIds" /> say of it under <paramref name="calendar" />, by its id.</summary>
    Task<IReadOnlyDictionary<long, ProjectStatusReadout>> ReadStatusesAsync(IReadOnlyCollection<long> projectIds, WorkingCalendar calendar, CancellationToken cancellationToken);

    /// <summary>Those of <paramref name="projects" /> that owe an update due today or late under <paramref name="calendar" />, with what each owes.</summary>
    Task<IReadOnlyList<ProjectOwing>> ReadAsync(IQueryable<Project> projects, WorkingCalendar calendar, CancellationToken cancellationToken);

    /// <summary>When the next update of each of <paramref name="projects" /> is due under <paramref name="calendar" />, a missed one while it is late; a project that owes none is left out.</summary>
    Task<IReadOnlyList<ProjectStatusDue>> ReadNextAsync(IQueryable<Project> projects, WorkingCalendar calendar, CancellationToken cancellationToken);

    /// <summary>As <see cref="ReadAsync" />, over the first page by id of those of <paramref name="projects" /> that are open, unarchived Delivery projects with a cadence.</summary>
    Task<StatusOwingPage> ReadPageAsync(IQueryable<Project> projects, WorkingCalendar calendar, CancellationToken cancellationToken);
}
