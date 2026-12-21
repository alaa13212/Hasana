using Hasana.Application.Calendar;
using Hasana.Application.Projects;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class MilestoneReader(HasanaDbContext db, IVisibility visibility, IWorkingCalendarService calendars, TimeProvider clock) : IMilestoneReader
{
    public Task<MilestoneCount> CountAsync(long projectId, CancellationToken cancellationToken) => CountAsync(Owned(projectId), cancellationToken);

    public async Task<ProjectMilestones> ReadAsync(long projectId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> readable = Owned(projectId).Where(scope.Tasks);
        TaskItem? lastReached = await readable.WhereReached()
            .OrderByDescending(task => task.DueDate != null).ThenByDescending(task => task.DueDate).ThenByDescending(task => task.ClosedAt)
            .FirstOrDefaultAsync(cancellationToken);
        List<TaskItem> open = await readable.OpenNextFirst()
            .Take(ProjectMilestones.MAX_LISTED - (lastReached is null ? 0 : 1))
            .ToListAsync(cancellationToken);
        DateOnly today = (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today;
        MilestoneCount counted = await CountAsync(readable, cancellationToken);
        MilestoneProgress progress = MilestoneProgress.From(new MilestoneReadout(counted.Count, counted.ReachedCount, open.FirstOrDefault()), today);
        IEnumerable<TaskItem> listed = lastReached is null ? open : open.Prepend(lastReached);
        return new ProjectMilestones(progress, listed.Select(task => MilestoneView.From(task, today)).ToList());
    }

    /// <summary>The project's Milestones still open or reached; a Rejected one is dropped, neither counted nor listed.</summary>
    private IQueryable<TaskItem> Owned(long projectId) =>
        db.Tasks.AsNoTracking().WhereStandingMilestone().Where(task => task.ProjectId == projectId);

    private static async Task<MilestoneCount> CountAsync(IQueryable<TaskItem> milestones, CancellationToken cancellationToken) =>
        new(await milestones.CountAsync(cancellationToken), await milestones.WhereReached().CountAsync(cancellationToken));
}
