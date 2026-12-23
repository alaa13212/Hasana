using System.Text.Json.Serialization;

namespace Hasana.Application.Tasks;

/// <summary>What the caller may change of a task from its row in a list: whether they may assign it, and what they may do to its dates; <paramref name="Dates" /> is null once it is closed.</summary>
public sealed record TaskRowRights(long TaskId, bool CanAssign, TaskDateRights? Dates = null)
{
    /// <summary>Whether the caller may change the Due date.</summary>
    [JsonIgnore]
    public bool CanChangeDates => Dates?.CanChange == true;

    /// <summary>Whether the caller may give the task a Start date beside its Due date or change the one it has.</summary>
    [JsonIgnore]
    public bool CanChangeStart => Dates?.CanChangeStart == true;
}
