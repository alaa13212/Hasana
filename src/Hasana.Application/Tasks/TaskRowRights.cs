using System.Text.Json.Serialization;

namespace Hasana.Application.Tasks;

/// <summary>What the caller may do to a task from its row in a list: whether they may assign it, and what they may do to its dates; <paramref name="Dates" /> is null once it is closed.</summary>
/// <param name="Acts">What else they may do; null when that is not told.</param>
/// <param name="TakenOnInTeamId">The other team in which they would take the task on; null for the task's own team.</param>
public sealed record TaskRowRights(long TaskId, bool CanAssign, TaskDateRights? Dates, TaskActs? Acts = null, long? TakenOnInTeamId = null)
{
    /// <summary>Whether the caller may change the Due date.</summary>
    [JsonIgnore]
    public bool CanChangeDates => Dates?.CanChange == true;

    /// <summary>Whether the caller may give the task a Start date beside its Due date or change the one it has.</summary>
    [JsonIgnore]
    public bool CanChangeStart => Dates?.CanChangeStart == true;

    /// <summary>The rights to the task with <paramref name="taskId" /> as <paramref name="readout" /> holds them.</summary>
    public static TaskRowRights From(long taskId, TaskRowReadout readout) => new(taskId, readout.CanAssign, readout.Dates, readout.Acts, readout.OwnTeamId);

    /// <summary>Whether the caller may do <paramref name="act" />; false when that is not told.</summary>
    public bool Allows(TaskActs act) => Acts is { } acts && acts.HasFlag(act);
}
