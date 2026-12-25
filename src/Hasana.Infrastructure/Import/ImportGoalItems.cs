using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Goals;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportGoalItems(HasanaDbContext db, IGoalTrees trees) : IImportGoalItems
{
    /// <summary>The entries of a goal that arrived without the measure it had in Asana.</summary>
    private static readonly ImportReportKind[] MEASURE_DROPPED = [ImportReportKind.GoalByHandDropped, ImportReportKind.GoalByProjectTasksDropped, ImportReportKind.GoalByTasksDropped, ImportReportKind.GoalByOutsideDropped];

    /// <summary>The entries of a goal that arrived at another figure than it was at in Asana.</summary>
    private static readonly ImportReportKind[] FIGURE_CHANGED = [ImportReportKind.GoalSumMadeAverage, ImportReportKind.GoalFigureChanged];

    public async Task ConnectAsync(ImportedGoal arrival, CancellationToken cancellationToken)
    {
        (GoalFacts facts, Goal goal, AsanaGoalMeasure brought, ImportReport report) = arrival;
        bool hasLost = facts.Items is null;
        if (hasLost)
            report.Add(new ReportedLoss(ImportReportKind.GoalItemsUnavailable));

        AsanaGoalItems items = facts.Items ?? AsanaGoalItems.NONE;
        foreach (decimal weight in items.WithheldWeights)
        {
            report.Add(new ReportedLoss(ImportReportKind.GoalItemWithheld));
            hasLost |= weight > 0;
        }

        IReadOnlyDictionary<string, GoalItem> arrived = await ReadArrivedAsync(goal, items.Shared, cancellationToken);
        List<AsanaGoalItem> missing = items.Shared.Where(item => !arrived.ContainsKey(item.Gid)).ToList();
        report.AddRange(await LossesOfAsync(goal, missing, cancellationToken));
        hasLost |= missing.Any(item => item.CountedFor(goal.Measure));

        List<AsanaGoalItem> kept = items.Shared.Where(item => arrived.ContainsKey(item.Gid)).ToList();
        await AddAsync(goal, kept.Select(item => (item, arrived[item.Gid])).ToList(), cancellationToken);
        List<AsanaGoalItem> counted = kept.Where(item => item.CountedFor(goal.Measure)).ToList();
        List<ReportedLoss> changed = [.. await BacklogsAmongAsync(goal, counted, cancellationToken), .. await ChangedSubgoalsAmongAsync(goal, counted, cancellationToken)];
        report.AddRange(changed);
        hasLost |= changed.Count > 0;

        if (hasLost && !goal.IsClosed && goal.Measure.Kind.IsAutomatic())
        {
            report.Add(new ReportedLoss(ImportReportKind.GoalFigureChanged, brought.FigureText)
            {
                AsanaFigure = brought.Standing,
                Figure = (await trees.ReadAsync([goal.Id], cancellationToken)).StandingOf(goal.Id),
            });
        }
    }

    /// <summary>What the load of <paramref name="goal" /> made of those of <paramref name="items" /> it brought in, by their Asana ids, deleted ones too.</summary>
    private async Task<IReadOnlyDictionary<string, GoalItem>> ReadArrivedAsync(Goal goal, IReadOnlyList<AsanaGoalItem> items, CancellationToken cancellationToken)
    {
        string[] gids = items.Select(item => item.Gid).ToArray();
        Dictionary<string, long> goals = await db.Goals.IgnoreQueryFilters().Where(other => other.ImportLoadId == goal.ImportLoadId && other.Id != goal.Id).ReadIdsByGidAsync(gids, cancellationToken);
        Dictionary<string, long> projects = await db.Projects.IgnoreQueryFilters().Where(project => project.ImportLoadId == goal.ImportLoadId).ReadIdsByGidAsync(gids, cancellationToken);
        Dictionary<string, long> portfolios = await db.Portfolios.Where(portfolio => portfolio.ImportLoadId == goal.ImportLoadId).ReadIdsByGidAsync(gids, cancellationToken);
        return ItemsOf(goals, GoalItemKind.Goal).Concat(ItemsOf(projects, GoalItemKind.Project)).Concat(ItemsOf(portfolios, GoalItemKind.Portfolio)).ToDictionary(item => item.Key, item => item.Value);

        static IEnumerable<KeyValuePair<string, GoalItem>> ItemsOf(Dictionary<string, long> ids, GoalItemKind kind) => ids.Select(row => KeyValuePair.Create(row.Key, new GoalItem(kind, row.Value)));
    }

    /// <summary>What the report says of each of <paramref name="missing" />: one that the load brings in only after the goal holds that goal, at some depth, itself.</summary>
    private async Task<IReadOnlyList<ReportedLoss>> LossesOfAsync(Goal goal, List<AsanaGoalItem> missing, CancellationToken cancellationToken)
    {
        string[] gids = missing.Select(item => item.Gid).ToArray();
        List<string> goals = await db.ImportLoadGoals.Where(row => row.LoadId == goal.ImportLoadId && gids.Contains(row.Goal.Gid)).Select(row => row.Goal.Gid).ToListAsync(cancellationToken);
        return missing.Select(item => new ReportedLoss(KindOf(item), item.Name)).ToList();

        ImportReportKind KindOf(AsanaGoalItem item)
        {
            if (item.IsTask)
                return ImportReportKind.GoalTaskDropped;

            return goals.Contains(item.Gid) ? ImportReportKind.GoalCircleDropped : ImportReportKind.GoalItemDropped;
        }
    }

    private async Task AddAsync(Goal goal, List<(AsanaGoalItem Asana, GoalItem Item)> kept, CancellationToken cancellationToken)
    {
        List<AsanaGoalItem> weighted = kept.Select(item => item.Asana).Where(item => item.Weight > 0).ToList();
        Dictionary<string, int> weights = weighted.Zip(GoalWeights.ToWhole(weighted.Select(item => item.Weight).ToList())).ToDictionary(pair => pair.First.Gid, pair => pair.Second);
        foreach ((AsanaGoalItem asana, GoalItem item) in kept)
        {
            GoalConnection connection = GoalConnection.Of(goal.Id, item);
            if (weights.TryGetValue(asana.Gid, out int weight))
                connection.Weight = weight;
            else if (asana.IsOfKindCountedBy(goal.Measure))
                connection.Weight = GoalConnection.RELATED_WEIGHT;

            db.GoalConnections.Add(connection);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>What the report says of those of the projects <paramref name="counted" /> that arrived as a Backlog.</summary>
    private async Task<IEnumerable<ReportedLoss>> BacklogsAmongAsync(Goal goal, List<AsanaGoalItem> counted, CancellationToken cancellationToken)
    {
        string[] gids = counted.Select(item => item.Gid).ToArray();
        List<string> backlogs = await db.Projects.IgnoreQueryFilters().Where(project => project.ImportLoadId == goal.ImportLoadId && project.Kind == ProjectKind.Backlog && gids.Contains(project.AsanaGid))
            .Select(project => project.AsanaGid!).ToListAsync(cancellationToken);
        return counted.Where(item => backlogs.Contains(item.Gid)).Select(item => new ReportedLoss(ImportReportKind.GoalBacklogNotCounted, item.Name));
    }

    /// <summary>What the report says of those of the sub-goals <paramref name="counted" /> that arrived without their measure or at another figure.</summary>
    private async Task<IEnumerable<ReportedLoss>> ChangedSubgoalsAmongAsync(Goal goal, List<AsanaGoalItem> counted, CancellationToken cancellationToken)
    {
        string[] gids = counted.Select(item => item.Gid).ToArray();
        ImportReportKind[] kinds = [.. MEASURE_DROPPED, .. FIGURE_CHANGED];
        List<ImportReportEntry> entries = await db.ImportReportEntries.AsNoTracking().Where(entry => entry.LoadId == goal.ImportLoadId && gids.Contains(entry.SourceGid) && kinds.Contains(entry.Kind)).ToListAsync(cancellationToken);
        ILookup<string, ImportReportKind> losses = entries.Where(entry => !HasSameFigures(entry)).ToLookup(entry => entry.SourceGid, entry => entry.Kind);
        return counted.Where(item => losses.Contains(item.Gid))
            .Select(item => new ReportedLoss(losses[item.Gid].Any(kind => MEASURE_DROPPED.Contains(kind)) ? ImportReportKind.GoalSubgoalUnmeasured : ImportReportKind.GoalSubgoalChanged, item.Name));
    }

    /// <summary>Whether <paramref name="entry" /> gives one figure for both Asana and Hasana, averages as the whole percents they show.</summary>
    private static bool HasSameFigures(ImportReportEntry entry) => entry is { AsanaFigure: { } asana, Figure: { } figure } && ShownOf(asana) == ShownOf(figure);

    private static decimal ShownOf(GoalStanding standing) => standing.Measure.Kind.IsAverage() ? decimal.Floor(standing.Current) : standing.Current;
}
