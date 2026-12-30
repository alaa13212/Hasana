using System.Text.Json.Serialization;
using Hasana.Domain.Teams;

namespace Hasana.Application.HomePages;

/// <summary>
///     How much work a team has: its open tasks and those of them that are late, wait in its Intake, or are in review or awaiting a decision, the tasks completed
///     within <see cref="NumberFilters.COMPLETED_DAYS" /> days, and its Delivery projects neither completed, archived nor starting later.
/// </summary>
public sealed record TeamNumbers(long TeamId, string TeamName, int OpenCount, int LateCount, int CompletedCount, int InIntakeCount, int UnderReviewCount, int ActiveProjectCount)
{
    /// <summary>Whether tasks are counted that the reader cannot read.</summary>
    public bool HasHiddenTasks { get; init; }

    /// <summary>Whether projects are counted that the reader cannot read.</summary>
    public bool HasHiddenProjects { get; init; }

    /// <summary>Whether there is nothing to count.</summary>
    [JsonIgnore]
    public bool IsNone => (OpenCount, LateCount, CompletedCount, InIntakeCount, UnderReviewCount, ActiveProjectCount) == default;

    /// <summary>The numbers of <paramref name="team" /> among those <paramref name="readout" /> counted.</summary>
    public static TeamNumbers From(Team team, TeamNumbersReadout readout)
    {
        TeamTaskCounts tasks = readout.Tasks.GetValueOrDefault(team.Id) ?? new TeamTaskCounts();
        TeamProjectCounts projects = readout.ActiveProjects.GetValueOrDefault(team.Id) ?? new TeamProjectCounts();
        return new TeamNumbers(team.Id, team.Name, tasks.Open, tasks.Late, tasks.Completed, tasks.InIntake, tasks.UnderReview, projects.Active)
        {
            HasHiddenTasks = tasks.Hidden > 0,
            HasHiddenProjects = projects.Hidden > 0,
        };
    }
}
