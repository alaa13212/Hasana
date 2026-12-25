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

internal sealed class ReportReader(
    HasanaDbContext db,
    ICurrentSession session,
    IProjectAccess projects,
    IPortfolioAccess portfolios,
    IPortfolioTree portfolioTree,
    ICycleTimeReader cycleTimes,
    IReportAskReader asks,
    IWorkingCalendarService calendars,
    TimeProvider clock) : IReportReader
{
    public async Task<ReportWindow> ReadWindowAsync(ReportQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        return new ReportWindow(query.DatesOn(calendar.Today), calendar);
    }

    public ReportedWork OpenMine()
    {
        long callerId = session.RequirePersonId();
        return new ReportedWork(EverWith(callerId), db.RoundAsks.Where(ask => ask.PersonId == callerId))
        {
            AssigneeId = callerId,
            Groupings = [ReportGrouping.Project, ReportGrouping.ReviewType, ReportGrouping.Tag],
        };
    }

    public Task<ReportedWork> OpenAsync(ReportSubject subject, CancellationToken cancellationToken) => subject.Kind switch
    {
        ReportSubjectKind.Team => OpenTeamAsync(subject.Id, cancellationToken),
        ReportSubjectKind.Project => OpenProjectAsync(subject.Id, cancellationToken),
        _ => OpenPortfolioAsync(subject.Id, cancellationToken),
    };

    public async Task<ReportReading> ReadAsync(ReportedWork work, ReportSpan span, CancellationToken cancellationToken)
    {
        IQueryable<RoundAsk> asked = work.Asks.AskedIn(span.From, span.Until);
        bool isOfOnePerson = work.AssigneeId is not null;
        IReadOnlyList<ReviewerAsk> read = isOfOnePerson ? await asks.ReadAsync(asked, cancellationToken) : await asks.ReadPassedAsync(asked, cancellationToken);
        CompletedWork completed = new(work.Tasks, span.From, span.Until) { AssigneeId = work.AssigneeId, TeamIds = work.TeamIds, IsByTeam = span.IsByTeam };
        return new ReportReading(await cycleTimes.ReadAsync(completed, span.Calendar, cancellationToken), read, isOfOnePerson);
    }

    private async Task<ReportedWork> OpenTeamAsync(long teamId, CancellationToken cancellationToken)
    {
        TeamSubtree shown = await db.ReadTeamSubtreeAsync(teamId, cancellationToken);
        if (!shown.Tree.RightsIn(teamId, await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken)).Has(TeamRight.SeeWorkload))
            throw new RefusedException(Refusal.ReportNotAllowed);

        return HeldBy(shown.Ids);
    }

    private async Task<ReportedWork> OpenProjectAsync(long projectId, CancellationToken cancellationToken)
    {
        await projects.RequireReadAsync(projectId, cancellationToken);
        return ListedAs(db.TaskIdsReadThrough(projectId)) with { Groupings = [ReportGrouping.ReviewType, ReportGrouping.Team, ReportGrouping.Tag] };
    }

    private async Task<ReportedWork> OpenPortfolioAsync(long portfolioId, CancellationToken cancellationToken)
    {
        await portfolios.RequireReadAsync(portfolioId, cancellationToken);
        IQueryable<long> projectIds = (await portfolioTree.ReadReadableProjectsUnderAsync(portfolioId, cancellationToken)).Select(project => project.Id);
        return ListedAs(db.TaskIdsReadThrough(db.TaskHomes.Where(home => projectIds.Contains(home.ProjectId)))) with
        {
            ProjectIds = projectIds,
            Groupings = [ReportGrouping.Project, ReportGrouping.Team, ReportGrouping.ReviewType, ReportGrouping.Tag],
        };
    }

    /// <summary>The tasks the person with <paramref name="personId" /> had at any time.</summary>
    private IQueryable<TaskItem> EverWith(long personId) => db.Tasks.Where(task => db.TaskActivities
        .Any(entry => entry.TaskId == task.Id && (entry.AssigneeId == personId || (ActivityKindExtensions.GIVING_KINDS.Contains(entry.Kind) && entry.TargetId == personId))));

    /// <summary>The tasks with <paramref name="taskIds" />, whole, and the reviews and decisions asked on them.</summary>
    private ReportedWork ListedAs(IQueryable<long> taskIds) =>
        new(db.Tasks.Where(task => taskIds.Contains(task.Id)), db.RoundAsks.Where(ask => ask.FirstAskId == null && taskIds.Contains(ask.TaskId))) { Groupings = [] };

    /// <summary>
    ///     The part of each task in which one of the teams with <paramref name="teamIds" /> had it, and the reviews and decisions that wait on it now or ended
    ///     meanwhile; a task with no team is with the owning project's.
    /// </summary>
    private ReportedWork HeldBy(long[] teamIds) => new(
        db.Tasks.Where(task => teamIds.Contains(task.AssigneeTeamId ?? task.Project.TeamId)
                               || db.TaskActivities.Any(entry => entry.TaskId == task.Id && entry.AssigneeTeamId != null && teamIds.Contains(entry.AssigneeTeamId.Value))),
        db.HeldAsks().Where(held => held.Ask.FirstAskId == null && teamIds.Contains(held.TeamId)).Select(held => held.Ask))
    {
        TeamIds = teamIds,
        Groupings = teamIds.Length > 1
            ? [ReportGrouping.Team, ReportGrouping.Project, ReportGrouping.ReviewType, ReportGrouping.Tag]
            : [ReportGrouping.Project, ReportGrouping.ReviewType, ReportGrouping.Tag],
    };
}
