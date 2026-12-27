using Hasana.Application.Goals;
using Hasana.Domain.Goals;

namespace Hasana.Infrastructure.Goals;

/// <summary>The goals of a list that <paramref name="query" /> folds open, found level by level from the top, and what connects them to the goals under them.</summary>
internal sealed class Unfolding(GoalsQuery query)
{
    private readonly HashSet<long> _askedIds = query.OpenedIds.Distinct().Take(GoalsQuery.MAX_OPENED).ToHashSet();
    private readonly HashSet<long> _openedIds = [];
    private readonly List<GoalConnection> _connections = [];

    /// <summary>The ids of the goals folded open.</summary>
    public IReadOnlyCollection<long> OpenedIds => _openedIds;

    /// <summary>What connects the goals folded open to those right under them.</summary>
    public IReadOnlyList<GoalConnection> Connections => _connections;

    /// <summary>The ids of the goals of <paramref name="top" /> that may be folded open.</summary>
    public IReadOnlyList<long> Start(IReadOnlyList<GoalListRow> top) =>
        top.Where(row => _askedIds.Contains(row.Goal.Id) || (query.IsUnfolded && row.ListedSubgoalCount > 0)).Select(row => row.Goal.Id).ToList();

    /// <summary>Folds open the goals of <paramref name="level" />, as many as the list still takes, over <paramref name="connections" />; the ids of the goals under them that may be folded open next.</summary>
    public IReadOnlyList<long> Open(IReadOnlyList<long> level, IReadOnlyList<GoalConnection> connections)
    {
        ILookup<long, GoalConnection> under = connections.ToLookup(connection => connection.GoalId);
        List<long> opened = level.Where(_askedIds.Contains).ToList();
        int room = GoalsQuery.MAX_OPENED - _openedIds.Union(_askedIds).Count();
        opened.AddRange(level.Where(goalId => !_askedIds.Contains(goalId) && under.Contains(goalId)).Take(room));
        _openedIds.UnionWith(opened);
        List<GoalConnection> followed = opened.SelectMany(goalId => under[goalId]).ToList();
        _connections.AddRange(followed);
        return followed.Select(connection => connection.SubgoalId!.Value).Distinct().Where(goalId => !_openedIds.Contains(goalId) && (query.IsUnfolded || _askedIds.Contains(goalId))).ToList();
    }
}
