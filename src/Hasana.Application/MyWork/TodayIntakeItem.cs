using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Application.MyWork;

/// <summary>A task past the triage target in the Intake of a team the person leads or dispatches for.</summary>
public sealed record TodayIntakeItem(long TaskId, string Name, long TeamId, string TeamName)
{
    /// <summary>The item <paramref name="task" /> is in the Intake of <paramref name="team" />.</summary>
    public static TodayIntakeItem From(TaskItem task, Team team) => new(task.Id, task.Name, team.Id, team.Name);
}
