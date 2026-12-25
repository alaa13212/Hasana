using System.Globalization;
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
    /// <summary>The culture a goal's figure is written in, as Asana's is.</summary>
    private static readonly CultureInfo WRITTEN_IN = CultureInfo.InvariantCulture;

    public async Task ConnectAsync(ImportedGoal arrival, CancellationToken cancellationToken)
    {
        (GoalFacts facts, Goal goal, AsanaGoalMeasure brought, ImportReport report) = arrival;
        bool hasLost = facts.Items is null;
        if (hasLost)
            report.Add(new ReportedLoss(ImportReportKind.GoalItemsUnavailable));

        IReadOnlyList<AsanaGoalItem> items = facts.Items ?? [];
        IReadOnlyDictionary<string, GoalItem> arrived = await ReadArrivedAsync(goal, items, cancellationToken);
        foreach (AsanaGoalItem missing in items.Where(item => !arrived.ContainsKey(item.Gid)))
        {
            report.Add(new ReportedLoss(await KindOfLossAsync(goal, missing, cancellationToken), missing.Name));
            hasLost |= missing.CountedFor(goal.Measure);
        }

        List<AsanaGoalItem> kept = items.Where(item => arrived.ContainsKey(item.Gid)).ToList();
        await AddAsync(goal, kept.Select(item => (item, arrived[item.Gid])).ToList(), cancellationToken);
        foreach (AsanaGoalItem backlog in await BacklogsAmongAsync(goal, kept.Where(item => item.CountedFor(goal.Measure)).ToList(), cancellationToken))
        {
            report.Add(new ReportedLoss(ImportReportKind.GoalBacklogNotCounted, backlog.Name));
            hasLost = true;
        }

        if (hasLost && !goal.IsClosed && goal.Measure.Kind.IsAutomatic())
        {
            GoalStanding? standing = (await trees.ReadAsync([goal.Id], cancellationToken)).StandingOf(goal.Id);
            report.Add(new ReportedLoss(ImportReportKind.GoalFigureChanged, brought.FigureText ?? FigureOf(brought.Standing)) { Figure = FigureOf(standing) });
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

    /// <summary>What the report says of <paramref name="missing" />: one that the load brings in only after the goal holds that goal, at some depth, itself.</summary>
    private async Task<ImportReportKind> KindOfLossAsync(Goal goal, AsanaGoalItem missing, CancellationToken cancellationToken)
    {
        if (missing.IsTask)
            return ImportReportKind.GoalTaskDropped;

        return await db.ImportLoadGoals.AnyAsync(row => row.LoadId == goal.ImportLoadId && row.Goal.Gid == missing.Gid, cancellationToken) ? ImportReportKind.GoalCircleDropped : ImportReportKind.GoalItemDropped;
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

    /// <summary>Those of the projects <paramref name="counted" /> that arrived as a Backlog.</summary>
    private async Task<IReadOnlyList<AsanaGoalItem>> BacklogsAmongAsync(Goal goal, List<AsanaGoalItem> counted, CancellationToken cancellationToken)
    {
        string[] gids = counted.Select(item => item.Gid).ToArray();
        List<string> backlogs = await db.Projects.IgnoreQueryFilters().Where(project => project.ImportLoadId == goal.ImportLoadId && project.Kind == ProjectKind.Backlog && gids.Contains(project.AsanaGid))
            .Select(project => project.AsanaGid!).ToListAsync(cancellationToken);
        return counted.Where(item => backlogs.Contains(item.Gid)).ToList();
    }

    /// <summary><paramref name="standing" /> as text, such as "62%" or "1,200 SAR", an average in whole percent; null for nowhere.</summary>
    private static string? FigureOf(GoalStanding? standing)
    {
        if (standing is not { Measure: { } measure, Current: { } current })
            return null;

        return measure.Kind.HasUnit() ? $"{current.ToGroupedString(WRITTEN_IN)} {measure.Unit}".TrimEnd() : $"{decimal.Floor(current).ToGroupedString(WRITTEN_IN)}%";
    }
}
