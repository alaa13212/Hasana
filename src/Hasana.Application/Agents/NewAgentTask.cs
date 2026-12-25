using System.Text.Json.Serialization;

namespace Hasana.Application.Agents;

/// <summary>What an agent creating a task asks; <c>RequestToTeamId</c> asks that team for the work, so the task waits in its Intake; <c>DueDate</c> and <c>StartDate</c> plan its dates, <c>Repeat</c> makes it repeat from its Due date, and <c>IsMilestone</c> marks it a Milestone of its Delivery project, whose <c>DueDate</c> is then a plain date. With <c>TemplateId</c> the task is made from that Task template of the project, which takes only a <c>Name</c> and <c>SectionId</c> beside it.</summary>
public sealed record NewAgentTask(long ProjectId, string Name, long? SectionId = null, string? Description = null, long? RequestToTeamId = null, IReadOnlyList<AgentFile>? Files = null, IReadOnlyList<AgentLink>? Links = null, DateOnly? DueDate = null, DateOnly? StartDate = null, AgentRepeat? Repeat = null, bool IsMilestone = false, long? TemplateId = null)
{
    /// <summary>Whether it asks for something a Task template sets.</summary>
    [JsonIgnore]
    public bool HasPartOfTemplate => !string.IsNullOrWhiteSpace(Description) || RequestToTeamId is not null || Files is { Count: > 0 } || Links is { Count: > 0 }
                                     || DueDate is not null || StartDate is not null || Repeat is not null || IsMilestone;
}
