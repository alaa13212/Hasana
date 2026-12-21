using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Visibility;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Portfolios;

internal sealed class PortfolioProjectReader(HasanaDbContext db, IVisibility visibility, IProjectHeadlines headlines, ITaskFiltering filtering, IWorkingCalendarService calendars, TimeProvider clock) : IPortfolioProjectReader
{
    public async Task<IReadOnlyList<PortfolioProjectReadout>> ReadAsync(IQueryable<Project> projects, CancellationToken cancellationToken)
    {
        DateOnly today = (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today;
        List<ProjectCounts> counts = await CountAsync(projects, today, cancellationToken);
        IReadOnlyList<HeadlinedProject> headlined = await headlines.ReadAsync(projects, cancellationToken);
        return headlined.Join(counts, row => row.Project.Id, counted => counted.ProjectId,
            (row, counted) => new PortfolioProjectReadout(row.Project, row.Headline, counted.FactsOf(row.Project, today))).ToList();
    }

    /// <summary>What is counted for each of <paramref name="projects" />, of the tasks the caller may read.</summary>
    private async Task<List<ProjectCounts>> CountAsync(IQueryable<Project> projects, DateOnly today, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Expression<Func<TaskItem, bool>> isInIntake = await filtering.CompileAsync(new FilterRequest(OverviewCounts.IntakeFilter(), scope), cancellationToken) ?? (_ => true);
        IQueryable<TaskItem> milestones = db.Tasks.WhereStandingMilestone().Where(scope.Tasks).Where(task => projects.Any(project => project.Id == task.ProjectId));
        IQueryable<TaskItem> reached = milestones.WhereReached();
        IQueryable<TaskItem> nextFirst = milestones.OpenNextFirst();
        IQueryable<TaskItem> late = db.TasksLateOn(today).Where(scope.Tasks);
        IQueryable<TaskItem> waiting = db.Tasks.Where(task => task.ClosedAt == null).Where(scope.Tasks).Where(isInIntake);
        IQueryable<TaskHome> homes = db.TaskHomes;
        IQueryable<StatusUpdate> updates = db.StatusUpdates;
        return await projects.AsNoTracking().Select(project => new ProjectCounts
        {
            ProjectId = project.Id,
            Owner = project.Owner,
            MilestoneCount = milestones.Count(milestone => milestone.ProjectId == project.Id),
            ReachedMilestoneCount = reached.Count(milestone => milestone.ProjectId == project.Id),
            NextMilestone = nextFirst.Where(milestone => milestone.ProjectId == project.Id).FirstOrDefault(),
            LateTaskCount = homes.Count(home => home.ProjectId == project.Id && late.Any(task => task.Id == home.TaskId)),
            WaitingInIntakeCount = homes.Count(home => home.ProjectId == project.Id && waiting.Any(task => task.Id == home.TaskId)),
            LastStatusUpdateAt = updates.Where(update => update.ProjectId == project.Id).Max(update => (DateTimeOffset?)update.PostedAt),
        }).ToListAsync(cancellationToken);
    }

    /// <summary>What is counted for the project with <c>ProjectId</c>, with its Project owner and next Milestone.</summary>
    private sealed class ProjectCounts
    {
        public long ProjectId { get; init; }

        public Person? Owner { get; init; }

        public int MilestoneCount { get; init; }

        public int ReachedMilestoneCount { get; init; }

        public TaskItem? NextMilestone { get; init; }

        public int LateTaskCount { get; init; }

        public int WaitingInIntakeCount { get; init; }

        public DateTimeOffset? LastStatusUpdateAt { get; init; }

        /// <summary>What the table's columns say of <paramref name="project" />, which was counted, on <paramref name="today" />.</summary>
        public PortfolioProjectFacts FactsOf(Project project, DateOnly today)
        {
            MilestoneProgress? milestones = project.Kind == ProjectKind.Delivery
                ? new MilestoneProgress(MilestoneCount, ReachedMilestoneCount, NextMilestone is null ? null : MilestoneView.From(NextMilestone, today))
                : null;
            return new PortfolioProjectFacts(Owner is null ? null : PersonSummary.From(Owner), milestones, LateTaskCount, LastStatusUpdateAt, project.StartDate, WaitingInIntakeCount);
        }
    }
}
