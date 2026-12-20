using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reads which Delivery projects owe a Status update that is due today or late.</summary>
internal interface IStatusOwings
{
    /// <summary>Those of <paramref name="projects" /> that owe an update due today or late under <paramref name="calendar" />, with what each owes.</summary>
    Task<IReadOnlyList<ProjectOwing>> ReadAsync(IQueryable<Project> projects, WorkingCalendar calendar, CancellationToken cancellationToken);
}
