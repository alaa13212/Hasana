using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportMilestones(HasanaDbContext db, IImportedWork imported, ITaskOwnership ownership, IWorkingCalendarService calendars, TimeProvider clock) : IImportMilestones
{
    /// <summary>How many milestones change their project at once.</summary>
    private const int MILESTONES_PER_PAGE = 100;

    public async Task SettleAsync(long loadId, CancellationToken cancellationToken)
    {
        DateOnly today = (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today;
        long after = 0;
        while (await PageAfterAsync(loadId, after, cancellationToken) is { Length: > 0 } page)
        {
            long[] withSubtasks = await WithSubtasks(page).Select(task => task.Id).ToArrayAsync(cancellationToken);
            await imported.ChangeTasksAsync(new ImportedTasks(loadId, withSubtasks), async () =>
            {
                foreach (HandOver toDelivery in await ReadHandOversAsync(loadId, page, cancellationToken))
                    await MarkAsync(await MilestonesAmongAsync(loadId, await MoveWithSubtasksAsync(toDelivery, cancellationToken), cancellationToken), today, cancellationToken);
            }, cancellationToken);
            after = page[^1];
        }

        await Reported(loadId).Where(entry => db.Tasks.IgnoreQueryFilters().Any(task => task.ImportLoadId == loadId && task.AsanaGid == entry.SubjectGid && task.IsMilestone))
            .ExecuteDeleteAsync(cancellationToken);
    }

    private IQueryable<ImportReportEntry> Reported(long loadId) => db.ImportReportEntries.Where(entry => entry.LoadId == loadId && entry.Kind == ImportReportKind.MilestoneMadeTask);

    /// <summary>Whether a home of a task is a Delivery project the load brought in.</summary>
    private static Expression<Func<TaskHome, bool>> InDeliveryOf(long loadId) =>
        home => home.Project.ImportLoadId == loadId && home.Project.Kind == ProjectKind.Delivery && home.Project.DeletedAt == null;

    /// <summary>The milestones a Backlog of the load owns and a Delivery project of the load lists too.</summary>
    private IQueryable<TaskItem> Misplaced(long loadId)
    {
        Expression<Func<TaskHome, bool>> inDelivery = InDeliveryOf(loadId);
        return db.Tasks.IgnoreQueryFilters()
            .Where(task => task.ImportLoadId == loadId && task.ParentId == null && task.Project.Kind == ProjectKind.Backlog && Reported(loadId).Any(entry => entry.SubjectGid == task.AsanaGid)
                           && task.Homes.AsQueryable().Any(inDelivery));
    }

    private IQueryable<TaskItem> WithSubtasks(long[] taskIds) =>
        db.Tasks.IgnoreQueryFilters().Where(task => taskIds.Contains(task.Id) || task.Ancestors.Any(above => taskIds.Contains(above.AncestorId)));

    private Task<long[]> PageAfterAsync(long loadId, long after, CancellationToken cancellationToken) =>
        Misplaced(loadId).Where(task => task.Id > after).OrderBy(task => task.Id).Select(task => task.Id).Take(MILESTONES_PER_PAGE).ToArrayAsync(cancellationToken);

    /// <summary>The ids of the milestones among <paramref name="taskIds" /> to hand over, grouped by the project that owns them and the first Delivery project of the load that lists them.</summary>
    private async Task<List<HandOver>> ReadHandOversAsync(long loadId, long[] taskIds, CancellationToken cancellationToken)
    {
        Expression<Func<TaskHome, bool>> inDelivery = InDeliveryOf(loadId);
        return (await Misplaced(loadId).Where(task => taskIds.Contains(task.Id))
                .Select(task => new { task.Id, task.ProjectId, ToProjectId = task.Homes.AsQueryable().Where(inDelivery).Min(home => home.ProjectId) }).ToListAsync(cancellationToken))
            .GroupBy(task => (task.ProjectId, task.ToProjectId), task => task.Id)
            .Select(group => new HandOver(group.Key.ProjectId, group.Key.ToProjectId, group.ToArray())).ToList();
    }

    /// <summary>Makes the Delivery project the owner of the milestones and their subtasks and moves the assignments to its team; answers all of them.</summary>
    private async Task<List<TaskItem>> MoveWithSubtasksAsync(HandOver toDelivery, CancellationToken cancellationToken)
    {
        await ownership.HandOverAsync(toDelivery, cancellationToken);
        long leftTeamId = await db.Projects.IgnoreQueryFilters().Where(project => project.Id == toDelivery.FromProjectId).Select(project => project.TeamId).SingleAsync(cancellationToken);
        List<TaskItem> moved = await WithSubtasks([.. toDelivery.TaskIds]).Include(task => task.Project).ToListAsync(cancellationToken);
        foreach (TaskItem task in moved.Where(task => task.AssigneeId is not null && task.AssigneeTeamId == leftTeamId))
            task.AssigneeTeamId = task.Project.TeamId;

        return moved;
    }

    /// <summary>Those of <paramref name="moved" /> that the load with the id <paramref name="loadId" /> made tasks of Asana's milestones.</summary>
    private async Task<List<TaskItem>> MilestonesAmongAsync(long loadId, List<TaskItem> moved, CancellationToken cancellationToken)
    {
        string[] gids = moved.Select(task => task.AsanaGid).OfType<string>().ToArray();
        HashSet<string> milestoneGids = (await Reported(loadId).Where(entry => gids.Contains(entry.SubjectGid!)).Select(entry => entry.SubjectGid!).ToListAsync(cancellationToken)).ToHashSet();
        return moved.Where(task => task.ImportLoadId == loadId && milestoneGids.Contains(task.AsanaGid!)).ToList();
    }

    /// <summary>Marks each of <paramref name="milestones" /> a Milestone, one whose date passed before <paramref name="today" /> as already told of, and lists the Start dates they drop.</summary>
    private async Task MarkAsync(List<TaskItem> milestones, DateOnly today, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<long, DateMove> droppedStarts = await db.MarkMilestonesAsync(milestones, cancellationToken);
        foreach (TaskItem milestone in milestones)
        {
            milestone.CountPassedMilestoneDateAsTold(today);
            if (droppedStarts[milestone.Id].From is { } start)
                ReportDroppedStart(milestone, start);
        }
    }

    private void ReportDroppedStart(TaskItem milestone, DateOnly start)
    {
        ImportReport report = new(new ImportSource(milestone.ImportLoadId!.Value, milestone.Project.AsanaGid!, milestone.Project.Name));
        report.Add(new ReportedLoss(ImportReportKind.TaskStartDateDropped, milestone.Name, start) { Gid = milestone.AsanaGid });
        db.ImportReportEntries.AddRange(report.Entries);
    }
}
