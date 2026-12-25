using Hasana.Domain.Teams;

namespace Hasana.Application.HomePages;

/// <summary>
///     How much work a team has: its open tasks and those of them that are late, wait in its Intake, or are in review or awaiting a decision, the tasks completed
///     within <see cref="NumberFilters.COMPLETED_DAYS" /> days, and its Delivery projects neither completed, archived nor starting later.
/// </summary>
public sealed record TeamNumbers(long TeamId, string TeamName, int OpenCount, int LateCount, int CompletedCount, int InIntakeCount, int UnderReviewCount, int ActiveProjectCount)
{
    /// <summary>The numbers of <paramref name="team" /> among those <paramref name="readout" /> counted.</summary>
    public static TeamNumbers From(Team team, TeamNumbersReadout readout)
    {
        return new TeamNumbers(team.Id, team.Name, In(readout.Open), In(readout.Late), In(readout.Completed), In(readout.InIntake), In(readout.UnderReview), In(readout.ActiveProjects));

        int In(IReadOnlyDictionary<long, int> counts) => counts.GetValueOrDefault(team.Id);
    }
}
