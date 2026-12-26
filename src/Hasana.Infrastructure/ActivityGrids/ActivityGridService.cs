using Hasana.Application.ActivityGrids;
using Hasana.Application.Calendar;
using Hasana.Application.Refusals;
using Hasana.Domain.Calendar;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Portfolios;
using Hasana.Infrastructure.Projects;

namespace Hasana.Infrastructure.ActivityGrids;

internal sealed class ActivityGridService(
    HasanaDbContext db,
    IFinishedWorkReader finished,
    IProjectAccess projects,
    IPortfolioAccess portfolios,
    IPortfolioTree portfolioTree,
    IWorkingCalendarService calendars,
    TimeProvider clock) : IActivityGridService
{
    /// <summary>How many pieces of work a day's list starts with.</summary>
    private const int LATEST = 10;

    public async Task<ActivityGridView> GetAsync(ActivityGridQuery query, CancellationToken cancellationToken)
    {
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        DateOnly today = calendar.Today;
        ActivityGridDates dates = query.DatesOn(today);
        HeldWork work = await HeldByAsync(query.Subject, cancellationToken);
        return ActivityGridView.Of(dates, new ActivityGridReadout(
            await finished.CountAsync(new FinishedWorkQuery(work, FinishedWorkSpan.Of(dates, calendar)), cancellationToken),
            await finished.ReadYearsAsync(new FinishedWorkQuery(work, FinishedWorkSpan.Before(today.Year, calendar)), cancellationToken)));
    }

    public async Task<ActivityGridDayView> GetDayAsync(ActivityGridDayQuery query, CancellationToken cancellationToken)
    {
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        FinishedWorkSpan span = FinishedWorkSpan.Of(query.DatesOn(calendar.Today), calendar);
        FinishedWorkQuery day = new(await HeldByAsync(query.Subject, cancellationToken), span);
        return ActivityGridDayView.Of(await finished.ListAsync(day, query.IsWhole ? null : LATEST, cancellationToken), await finished.CountAsync(day, cancellationToken));
    }

    /// <summary>The work <paramref name="subject" /> holds now; refuses a subject the caller may not read.</summary>
    private async Task<HeldWork> HeldByAsync(ActivityGridSubject subject, CancellationToken cancellationToken)
    {
        long id = subject.Id;
        switch (subject.Kind)
        {
            case ActivityGridSubjectKind.Project:
                await projects.RequireReadAsync(id, cancellationToken);
                return In(db.Projects.Where(project => project.Id == id).Select(project => project.Id));
            case ActivityGridSubjectKind.Team:
                long[] teamIds = (await db.ReadTeamSubtreeAsync(id, cancellationToken)).Ids;
                HeldWork owned = In(db.Projects.Where(project => teamIds.Contains(project.TeamId)).Select(project => project.Id));
                return owned with { TaskIds = owned.TaskIds.Union(db.Tasks.Where(task => task.AssigneeTeamId != null && teamIds.Contains(task.AssigneeTeamId.Value)).Select(task => task.Id)) };
            case ActivityGridSubjectKind.Portfolio:
                await portfolios.RequireReadAsync(id, cancellationToken);
                return In(portfolioTree.ProjectsUnder(id).Select(project => project.Id));
            case ActivityGridSubjectKind.Organisation:
                return new HeldWork(db.Tasks.Select(task => task.Id), db.Projects.Select(project => project.Id));
            default:
                throw new RefusedException(Refusal.InvalidActivityGrid);
        }
    }

    /// <summary>The projects with <paramref name="projectIds" /> and every task and subtask in them.</summary>
    private HeldWork In(IQueryable<long> projectIds) => new(db.TaskIdsReadThrough(db.TaskHomes.Where(home => projectIds.Contains(home.ProjectId))), projectIds);
}
