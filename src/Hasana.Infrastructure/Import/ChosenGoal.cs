using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>A crawled goal a load brings in, with its Goal team row, and the id of the team it goes to, null for none.</summary>
internal readonly record struct ChosenGoal(AsanaGoal Goal, long? TeamId)
{
    /// <summary>Whether the import is refused until the goal's row has a team, which an Organisation goal needs none of.</summary>
    public bool IsTeamMissing => TeamId is null && Goal.GoalTeamId is not null;
}
