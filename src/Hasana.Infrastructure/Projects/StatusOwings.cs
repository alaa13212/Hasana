using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class StatusOwings(HasanaDbContext db) : IStatusOwings
{
    public async Task<IReadOnlyList<ProjectOwing>> ReadAsync(IQueryable<Project> projects, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        List<LatestRow> rows = await projects.Where(project => project.Kind == ProjectKind.Delivery && project.StatusCadence != StatusCadence.Off)
            .Select(project => new LatestRow(project,
                db.StatusUpdates.Where(update => update.ProjectId == project.Id).OrderByDescending(update => update.PostedAt).ThenByDescending(update => update.Id)
                    .Select(update => (DateTimeOffset?)update.PostedAt).FirstOrDefault(),
                db.StatusUpdates.Where(update => update.ProjectId == project.Id).OrderByDescending(update => update.PostedAt).ThenByDescending(update => update.Id)
                    .Select(update => (StatusUpdateValue?)update.Value).FirstOrDefault()))
            .ToListAsync(cancellationToken);
        List<ProjectOwing> owing = [];
        foreach (LatestRow row in rows)
        {
            StatusMark? latest = row is { PostedAt: { } postedAt, Value: { } value } ? new StatusMark(postedAt, value) : null;
            if (StatusSchedule.Of(row.Project, calendar).OwingAfter(latest) is { } owed)
                owing.Add(new ProjectOwing(row.Project, owed));
        }

        return owing;
    }

    private sealed record LatestRow(Project Project, DateTimeOffset? PostedAt, StatusUpdateValue? Value);
}
