using Hasana.Application.Goals;
using Hasana.Domain.Goals;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Import;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Reads the goals an import brought on the workspace of <see cref="AsanaTeamRowImportTestsBase" />.</summary>
public abstract class AsanaGoalImportTestsBase(PostgresContainer postgres) : AsanaTeamRowImportTestsBase(postgres)
{
    private protected void Measure(string gid, string metric) => Crawl.DescribeGoal(gid, $$"""{"metric":{{metric}}}""");

    /// <summary>Makes the finished load one that runs with only the goal <paramref name="name" /> left to load, and returns the slice it waits for.</summary>
    private protected async Task<ImportSlice> BreakOffAsync(string name)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        await db.ImportLoads.ExecuteUpdateAsync(set => set.SetProperty(load => load.State, ImportLoadState.Running), Ct);
        await db.ImportLoadGoals.Where(row => row.Goal.Name == name).ExecuteUpdateAsync(set => set.SetProperty(row => row.IsDone, false), Ct);
        return await db.ImportLoads.Select(load => new ImportSlice(load.Id, load.Slice)).SingleAsync(Ct);
    }

    private protected async Task<long> GoalIdAsync(string name)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return await db.Goals.Where(goal => goal.Name == name).Select(goal => goal.Id).SingleAsync(Ct);
    }

    /// <summary>How the goal <paramref name="name" /> is measured and how far it is, as its page shows.</summary>
    private protected async Task<(GoalMeasure Measure, decimal? Current)> ProgressAsync(string name)
    {
        GoalProgress progress = await Workspace.Server.Api<IGoalProgressService>(Workspace.Admin.Browser).GetProgressAsync(await GoalIdAsync(name), Ct);
        return (progress.Measure, progress.Current);
    }

    /// <summary>The entries about goals in the latest Import report, in its order, those of one kind by what they name.</summary>
    private protected async Task<IReadOnlyList<(string Goal, ImportReportKind Kind, string? Subject)>> GoalEntriesAsync() =>
        (await Crawl.ReportAsync()).Entries.Where(entry => entry.SourceGid.StartsWith('6')).Select(entry => (entry.SourceName, entry.Kind, entry.Subject)).ToList();
}
