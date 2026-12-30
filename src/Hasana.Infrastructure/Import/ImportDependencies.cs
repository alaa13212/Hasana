using Hasana.Domain.Import;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Dependencies;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportDependencies(HasanaDbContext db, IImportedWork imported, IWorkChanges changes, IDependencyLinks links) : IImportDependencies
{
    /// <summary>How many dependencies are made at once.</summary>
    private const int DEPENDENCIES_PER_PAGE = 100;

    public async Task MakeAsync(long loadId, CancellationToken cancellationToken)
    {
        while (await NextPageAsync(loadId, cancellationToken) is { Count: > 0 } page)
        {
            Dictionary<string, long> taskIds = await TaskIdsAsync(loadId, page, cancellationToken);
            await imported.ChangeTasksAsync(new ImportedTasks(loadId, taskIds.Values.Order().ToArray()), () => MakePageAsync(page, taskIds, cancellationToken), cancellationToken);
        }
    }

    private Task<List<ImportedDependency>> NextPageAsync(long loadId, CancellationToken cancellationToken) =>
        db.ImportedDependencies.AsNoTracking().Where(kept => kept.LoadId == loadId).OrderBy(kept => kept.Id).Take(DEPENDENCIES_PER_PAGE).ToListAsync(cancellationToken);

    /// <summary>The ids of the tasks the load added for the Asana tasks of <paramref name="page" />, trashed ones too, by Asana id: of a task it added twice, the one that is no subtask, else the first.</summary>
    private async Task<Dictionary<string, long>> TaskIdsAsync(long loadId, List<ImportedDependency> page, CancellationToken cancellationToken)
    {
        string[] gids = page.SelectMany(kept => new[] { kept.BlockingGid, kept.BlockedGid }).Distinct().ToArray();
        return (await db.Tasks.IgnoreQueryFilters().AsNoTracking().Where(task => task.ImportLoadId == loadId && task.AsanaGid != null && gids.Contains(task.AsanaGid))
                .OrderBy(task => task.ParentId != null).ThenBy(task => task.Id)
                .Select(task => new { task.Id, Gid = task.AsanaGid! }).ToListAsync(cancellationToken))
            .DistinctBy(task => task.Gid).ToDictionary(task => task.Gid, task => task.Id);
    }

    /// <summary>Makes or drops each dependency of <paramref name="page" /> still kept and keeps it no longer, the tasks of <paramref name="taskIds" /> held.</summary>
    private async Task MakePageAsync(List<ImportedDependency> page, Dictionary<string, long> taskIds, CancellationToken cancellationToken)
    {
        long[] keptIds = page.Select(kept => kept.Id).ToArray();
        long[] heldIds = taskIds.Values.ToArray();
        HashSet<long> live = (await db.Tasks.Where(task => heldIds.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        foreach (ImportedDependency kept in await db.ImportedDependencies.Where(row => keptIds.Contains(row.Id)).OrderBy(row => row.Id).ToListAsync(cancellationToken))
        {
            db.ImportedDependencies.Remove(kept);
            if (!taskIds.TryGetValue(kept.BlockingGid, out long blockingId) || !taskIds.TryGetValue(kept.BlockedGid, out long blockedId))
                Report(kept, ImportReportKind.DependencyEndMissing);
            else if (!live.Contains(blockingId) || !live.Contains(blockedId))
                Report(kept, ImportReportKind.DependencyEndDeleted);
            else
                await LinkAsync(kept, new Dependency { BlockingTaskId = blockingId, BlockedTaskId = blockedId, Type = kept.Type ?? DependencyType.FinishToStart }, cancellationToken);
        }
    }

    /// <summary>Adds <paramref name="link" /> for <paramref name="kept" /> unless its two tasks are linked already, or reports why it may not be added.</summary>
    private async Task LinkAsync(ImportedDependency kept, Dependency link, CancellationToken cancellationToken)
    {
        if (await db.Dependencies.AnyAsync(other => other.BlockingTaskId == link.BlockingTaskId && other.BlockedTaskId == link.BlockedTaskId, cancellationToken))
            return;

        switch (await links.CheckNewAsync(link.BlockingTaskId, link.BlockedTaskId, cancellationToken))
        {
            case DependencyFault.Circle:
                Report(kept, ImportReportKind.DependencyCircleDropped);
                return;
            case DependencyFault.PastLimit:
                Report(kept, ImportReportKind.DependencyPastLimitDropped);
                return;
        }

        db.Dependencies.Add(link);
        await changes.SaveSoFarAsync(cancellationToken);
    }

    /// <summary>Lists <paramref name="kept" /> as dropped for <paramref name="kind" />, a task Asana did not name by its Asana id.</summary>
    private void Report(ImportedDependency kept, ImportReportKind kind)
    {
        ImportReport report = new(new ImportSource(kept.LoadId, kept.SourceGid, kept.SourceName));
        report.Add(new ReportedLoss(kind, kept.BlockedName ?? kept.BlockedGid) { Gid = kept.BlockedGid, WaitsOn = kept.BlockingName ?? kept.BlockingGid });
        db.ImportReportEntries.AddRange(report.Entries);
    }
}
