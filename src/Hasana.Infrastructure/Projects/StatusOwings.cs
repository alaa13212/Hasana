using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class StatusOwings(HasanaDbContext db) : IStatusOwings
{
    private const int PAGE_SIZE = 500;

    public async Task<IReadOnlyList<ProjectOwing>> ReadAsync(IQueryable<Project> projects, WorkingCalendar calendar, CancellationToken cancellationToken) =>
        OwingOf(await RowsOf(projects).ToListAsync(cancellationToken), calendar);

    public async Task<StatusOwingPage> ReadPageAsync(IQueryable<Project> projects, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        List<StatusRow> rows = await RowsOf(projects).OrderBy(row => row.Id).Take(PAGE_SIZE).ToListAsync(cancellationToken);
        return new StatusOwingPage(OwingOf(rows, calendar), rows.Count == PAGE_SIZE ? rows[^1].Id : null);
    }

    private static List<ProjectOwing> OwingOf(IEnumerable<StatusRow> rows, WorkingCalendar calendar)
    {
        List<ProjectOwing> owing = [];
        foreach (StatusRow row in rows)
        {
            StatusMark? latest = row is { LatestPostedAt: { } postedAt, LatestValue: { } value } ? new StatusMark(postedAt, value) : null;
            if (new StatusSchedule(row.Cadence, row.CadenceSetAt, calendar).OwingAfter(latest) is { } owed)
                owing.Add(new ProjectOwing(row, owed));
        }

        return owing;
    }

    private IQueryable<StatusRow> RowsOf(IQueryable<Project> projects) =>
        from project in projects
        where project.Kind == ProjectKind.Delivery && project.StatusCadence != StatusCadence.Off
        let latest = db.StatusUpdates.Where(update => update.ProjectId == project.Id)
            .OrderByDescending(update => update.PostedAt).ThenByDescending(update => update.Id)
            .Select(update => new { update.PostedAt, update.Value })
            .FirstOrDefault()
        select new StatusRow
        {
            Id = project.Id,
            Name = project.Name,
            Cadence = project.StatusCadence,
            CadenceSetAt = project.StatusCadenceSetAt,
            RemindedFor = project.StatusRemindedFor,
            LateToldFor = project.StatusLateToldFor,
            LatestPostedAt = latest == null ? null : (DateTimeOffset?)latest.PostedAt,
            LatestValue = latest == null ? null : (StatusUpdateValue?)latest.Value,
        };
}
