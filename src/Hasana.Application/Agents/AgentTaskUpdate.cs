namespace Hasana.Application.Agents;

/// <summary>What an agent updating a task asks; what it leaves out stays. A new description needs <c>PreviousDescription</c>, the one <c>get_task</c> gave, <c>SectionId</c> 0 means no section, and <c>TeamId</c> is only to be refused: an agent cannot hand a task to another team. <c>AddRelatedTaskIds</c> and <c>RemoveRelatedLinkIds</c> (the <c>LinkId</c> of a related task) relate and unrelate tasks as the person could; <c>IsMilestone</c> marks the task a Milestone or makes it an ordinary task again.</summary>
public sealed record AgentTaskUpdate(
    long TaskId,
    string? Name = null,
    string? Description = null,
    string? PreviousDescription = null,
    long? AssigneeId = null,
    long? TeamId = null,
    long? ProjectId = null,
    long? SectionId = null,
    IReadOnlyList<string>? AddTags = null,
    IReadOnlyList<string>? RemoveTags = null,
    IReadOnlyList<AgentFieldChange>? Fields = null,
    IReadOnlyList<long>? AddRelatedTaskIds = null,
    IReadOnlyList<long>? RemoveRelatedLinkIds = null,
    AgentRepeat? Repeat = null,
    bool? IsMilestone = null);
