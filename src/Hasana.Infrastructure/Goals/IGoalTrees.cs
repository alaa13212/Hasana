namespace Hasana.Infrastructure.Goals;

/// <summary>Reads goals with what their progress is worked out from, counting items the caller may not read.</summary>
internal interface IGoalTrees
{
    /// <summary>The goals with <paramref name="goalIds" /> and those at any depth under them that count towards one, without the other goals of the workspace.</summary>
    Task<GoalTree> ReadAsync(IReadOnlyCollection<long> goalIds, CancellationToken cancellationToken);
}
