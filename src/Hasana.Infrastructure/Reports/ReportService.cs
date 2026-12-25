using Hasana.Application.Calendar;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reports;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Portfolios;
using Hasana.Infrastructure.Projects;

namespace Hasana.Infrastructure.Reports;

internal sealed class ReportService(
    HasanaDbContext db,
    ICurrentSession session,
    IProjectAccess projects,
    IPortfolioAccess portfolios,
    IPortfolioTree portfolioTree,
    ICycleTimeReader cycleTimes,
    IReviewerTableReader reviewers,
    IOpenedReports openedReports,
    IWorkingCalendarService calendars,
    TimeProvider clock) : IReportService
{
    /// <summary>How many asks are read at once.</summary>
    private const int ASKS_PER_PAGE = 1000;

    public async Task<WorkReport> GetMineAsync(ReportPeriodQuery query, CancellationToken cancellationToken)
    {
        ReportWindow window = await ReadWindowAsync(query, cancellationToken);
        long callerId = session.RequirePersonId();
        CountedAsks asks = new(db.RoundAsks.Where(ask => ask.PersonId == callerId), AskTimes.FROM_ASK);
        return await ReadAsync(new ReportedWork(EverWith(callerId), asks) { AssigneeId = callerId }, window, cancellationToken);
    }

    public async Task<WorkReport> GetTeamAsync(long teamId, ReportPeriodQuery query, CancellationToken cancellationToken)
    {
        ReportWindow window = await ReadWindowAsync(query, cancellationToken);
        TeamSubtree shown = await db.ReadTeamSubtreeAsync(teamId, cancellationToken);
        if (!shown.Tree.RightsIn(teamId, await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken)).Has(TeamRight.SeeWorkload))
            throw new RefusedException(Refusal.ReportNotAllowed);

        WorkReport report = await ReadAsync(HeldBy(shown.Ids), window, cancellationToken);
        await openedReports.RememberAsync(new ReportSubject(ReportSubjectKind.Team, teamId), cancellationToken);
        return report;
    }

    public async Task<WorkReport> GetProjectAsync(long projectId, ReportPeriodQuery query, CancellationToken cancellationToken)
    {
        ReportWindow window = await ReadWindowAsync(query, cancellationToken);
        await projects.RequireReadAsync(projectId, cancellationToken);
        WorkReport report = await ReadAsync(ListedAs(db.TaskIdsReadThrough(projectId)), window, cancellationToken);
        await openedReports.RememberAsync(new ReportSubject(ReportSubjectKind.Project, projectId), cancellationToken);
        return report;
    }

    public async Task<WorkReport> GetPortfolioAsync(long portfolioId, ReportPeriodQuery query, CancellationToken cancellationToken)
    {
        ReportWindow window = await ReadWindowAsync(query, cancellationToken);
        await portfolios.RequireReadAsync(portfolioId, cancellationToken);
        IQueryable<long> projectIds = (await portfolioTree.ReadReadableProjectsUnderAsync(portfolioId, cancellationToken)).Select(project => project.Id);
        IQueryable<long> taskIds = db.TaskIdsReadThrough(db.TaskHomes.Where(home => projectIds.Contains(home.ProjectId)));
        WorkReport report = await ReadAsync(ListedAs(taskIds), window, cancellationToken);
        await openedReports.RememberAsync(new ReportSubject(ReportSubjectKind.Portfolio, portfolioId), cancellationToken);
        return report;
    }

    /// <summary>The times of <paramref name="asks" /> made in Hasana on tasks not deleted: those of the period under true, those of the period before under false.</summary>
    private static async Task<ILookup<bool, AskTimes>> ReadAsksAsync(CountedAsks asks, ReportWindow window, CancellationToken cancellationToken)
    {
        CountedAsks counted = asks with { Asks = asks.Asks.AskedIn(window.StartBefore, window.End) };
        List<AskTimes> times = new();
        for (long after = 0; ;)
        {
            List<AskTimes> page = await counted.ReadPageAsync(after, ASKS_PER_PAGE, cancellationToken);
            times.AddRange(page);
            if (page.Count < ASKS_PER_PAGE)
                return times.ToLookup(ask => window.Holds(ask.AskedAt));

            after = page[^1].Id;
        }
    }

    /// <summary>The tasks the person with <paramref name="personId" /> had at any time.</summary>
    private IQueryable<TaskItem> EverWith(long personId) => db.Tasks.Where(task => db.TaskActivities
        .Any(entry => entry.TaskId == task.Id && (entry.AssigneeId == personId || (ActivityKindExtensions.GIVING_KINDS.Contains(entry.Kind) && entry.TargetId == personId))));

    /// <summary>The tasks with <paramref name="taskIds" />, whole, and the reviews and decisions asked on them.</summary>
    private ReportedWork ListedAs(IQueryable<long> taskIds) =>
        new(db.Tasks.Where(task => taskIds.Contains(task.Id)), CountedAsks.OfReviews(db, db.RoundAsks.Where(ask => taskIds.Contains(ask.TaskId))));

    /// <summary>
    ///     The part of each task in which one of the teams with <paramref name="teamIds" /> had it, and the reviews and decisions that wait on it now or ended
    ///     meanwhile; a task with no team is with the owning project's.
    /// </summary>
    private ReportedWork HeldBy(long[] teamIds)
    {
        IQueryable<RoundAsk> asks = db.RoundAsks.Where(ask => teamIds.Contains(db.TaskActivities
            .Where(entry => entry.TaskId == ask.TaskId && entry.AssigneeTeamId != null
                            && (entry.At <= ask.AskedAt || db.RoundAsks.Any(part => (part.Id == ask.Id || part.FirstAskId == ask.Id) && (part.EndedAt == null || part.EndedAt > entry.At))))
            .OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id)
            .Select(entry => entry.AssigneeTeamId).FirstOrDefault() ?? ask.Task.Project.TeamId));
        return new ReportedWork(
            db.Tasks.Where(task => teamIds.Contains(task.AssigneeTeamId ?? task.Project.TeamId)
                                   || db.TaskActivities.Any(entry => entry.TaskId == task.Id && entry.AssigneeTeamId != null && teamIds.Contains(entry.AssigneeTeamId.Value))),
            CountedAsks.OfReviews(db, asks))
        {
            TeamIds = teamIds,
        };
    }

    private async Task<WorkReport> ReadAsync(ReportedWork work, ReportWindow window, CancellationToken cancellationToken)
    {
        ILookup<bool, AskTimes> asks = await ReadAsksAsync(work.Asks, window, cancellationToken);
        CycleTimeReading completed = await cycleTimes.ReadAsync(new CompletedWork(work.Tasks, window.StartBefore, window.End) { AssigneeId = work.AssigneeId, TeamIds = work.TeamIds }, window.Calendar, cancellationToken);
        ILookup<bool, CycleTime> tasks = completed.Times.ToLookup(task => window.Holds(task.CompletedAt));
        return new WorkReport(window.Dates, CycleFigures.From(tasks[true].ToList()), CycleFigures.From(tasks[false].ToList()),
            ReviewFigures.From(asks[true].ToList(), window.Moment), ReviewFigures.From(asks[false].ToList(), window.MomentBefore))
        {
            LeftOut = completed.LeftOut.Count(window.Holds),
            Points = window.Parts().Select(part => new ReportPoint(part.Dates, CycleFigures.From(tasks[true].Where(task => part.Holds(task.CompletedAt)).ToList()),
                ReviewFigures.From(asks[true].Where(ask => part.Holds(ask.AskedAt)).ToList(), window.Moment))).ToList(),
            Awaited = work.AssigneeId is null ? await reviewers.ReadAwaitedAsync(work.Asks.Asks, window, cancellationToken) : null,
            Given = work.TeamIds is { } teamIds ? await reviewers.ReadGivenAsync(teamIds, window, cancellationToken) : null,
        };
    }

    private async Task<ReportWindow> ReadWindowAsync(ReportPeriodQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        return new ReportWindow(query.DatesOn(calendar.Today), calendar);
    }
}
