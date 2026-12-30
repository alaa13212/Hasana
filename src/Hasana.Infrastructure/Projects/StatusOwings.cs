using Hasana.Application.Projects;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class StatusOwings(HasanaDbContext db) : IStatusOwings
{
    private const int PAGE_SIZE = 500;

    public async Task<IReadOnlyDictionary<long, ProjectStatusReadout>> ReadStatusesAsync(IReadOnlyCollection<long> projectIds, WorkingCalendar calendar, CancellationToken cancellationToken) =>
        await RowsOf(db.Projects.Where(project => projectIds.Contains(project.Id))).ToDictionaryAsync(row => row.Id, row => StatusOf(row, calendar), cancellationToken);

    public async Task<IReadOnlyList<ProjectOwing>> ReadAsync(IQueryable<Project> projects, WorkingCalendar calendar, CancellationToken cancellationToken) =>
        OwingOf(await RowsOf(WithCadence(projects)).ToListAsync(cancellationToken), calendar);

    public async Task<IReadOnlyList<ProjectStatusDue>> ReadNextAsync(IQueryable<Project> projects, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        List<StatusRow> rows = await RowsOf(WithCadence(projects)).ToListAsync(cancellationToken);
        return rows.Select(row => (row.Id, DueDate: ScheduleOf(row, calendar).NextAfter(LatestOf(row)))).Where(row => row.DueDate is not null).Select(row => new ProjectStatusDue(row.Id, row.DueDate!.Value)).ToList();
    }

    public async Task<StatusOwingPage> ReadPageAsync(IQueryable<Project> projects, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        List<StatusRow> rows = await RowsOf(WithCadence(projects).OrderBy(project => project.Id).Take(PAGE_SIZE)).OrderBy(row => row.Id).ToListAsync(cancellationToken);
        return new StatusOwingPage(OwingOf(rows, calendar), rows.Count == PAGE_SIZE ? rows[^1].Id : null);
    }

    /// <summary>The projects <see cref="StatusSchedule.Of" /> gives a cadence: Delivery projects with one that are neither completed nor archived.</summary>
    private static IQueryable<Project> WithCadence(IQueryable<Project> projects) =>
        projects.Where(project => project.Kind == ProjectKind.Delivery && project.StatusCadence != StatusCadence.Off && project.CompletedAt == null && !project.IsArchived);

    private static List<ProjectOwing> OwingOf(IEnumerable<StatusRow> rows, WorkingCalendar calendar)
    {
        List<ProjectOwing> owing = [];
        foreach (StatusRow row in rows)
        {
            if (ScheduleOf(row, calendar).OwingAfter(LatestOf(row)) is { } owed)
                owing.Add(new ProjectOwing(row, owed));
        }

        return owing;
    }

    private static ProjectStatusReadout StatusOf(StatusRow row, WorkingCalendar calendar)
    {
        bool isLate = ScheduleOf(row, calendar).OwingAfter(LatestOf(row)) is { IsLate: true };
        return row.LatestValue is null || row.IsGivenStatus
            ? ProjectStatusReadout.Saying(row.LatestValue, isLate)
            : ProjectStatusReadout.Without(row.IsReopened ? StatusGap.SinceReopening : StatusGap.NotCurrent, isLate);
    }

    private static StatusSchedule ScheduleOf(StatusRow row, WorkingCalendar calendar) =>
        new(row.Cadence, row.CadenceSetAt, calendar) { LateCarriedFor = row.LateCarriedFor, IsReopened = row.IsReopened };

    private static StatusMark? LatestOf(StatusRow row) => row is { LatestPostedAt: { } postedAt, LatestValue: { } value } ? new StatusMark(postedAt, value, row.IsLatestImported) : null;

    /// <summary>The rows of <paramref name="projects" />, each joined to its own newest Status update, found by id.</summary>
    private IQueryable<StatusRow> RowsOf(IQueryable<Project> projects)
    {
        IQueryable<StatusUpdate> newestFirst = db.StatusUpdates.NewestFirst();
        IQueryable<StatusUpdate> givingStatus = db.StatusUpdates.Where(StatusUpdate.GIVES_STATUS);
        IQueryable<Project> owing = WithCadence(db.Projects);
        return from project in projects
               let latestId = newestFirst.Where(update => update.ProjectId == project.Id)
                   .Select(update => (long?)update.Id)
                   .FirstOrDefault()
               join update in db.StatusUpdates on latestId equals update.Id into newest
               from latest in newest.DefaultIfEmpty()
               select new StatusRow
               {
                   Id = project.Id,
                   Name = project.Name,
                   Cadence = owing.Any(other => other.Id == project.Id) ? project.StatusCadence : StatusCadence.Off,
                   CadenceSetAt = project.StatusCadenceSetAt,
                   LateCarriedFor = project.StatusLateCarriedFor,
                   RemindedFor = project.StatusRemindedFor,
                   LateToldFor = project.StatusLateToldFor,
                   LatestPostedAt = latest == null ? null : latest.PostedAt,
                   LatestValue = latest == null ? null : latest.Value,
                   IsGivenStatus = latest != null && givingStatus.Any(update => update.Id == latest.Id),
                   IsLatestImported = latest != null && latest.IsImported,
                   IsReopened = project.IsReopened,
               };
    }
}
