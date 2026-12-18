using System.Text.Json.Serialization;

namespace Hasana.Application.Agents;

/// <summary>Where an agent puts a subtask among the others of its section: last unless <c>AfterSubtaskId</c> or <c>IsAtStart</c> says.</summary>
/// <param name="AfterSubtaskId">The subtask it goes after.</param>
/// <param name="IsAtStart">Whether it goes first, when no subtask is named.</param>
public sealed record AgentPlace(long? AfterSubtaskId = null, bool IsAtStart = false)
{
    /// <summary>Whether it goes last.</summary>
    [JsonIgnore]
    public bool IsLast => AfterSubtaskId is null && !IsAtStart;
}
