namespace Hasana.Application.Agents;

/// <summary>What an agent updating a task asks; what it leaves out stays. A new description needs <c>DescriptionVersion</c>, the one <c>get_task</c> gave, and <c>SectionId</c> 0 means no section.</summary>
public sealed record AgentTaskUpdate(
    long TaskId,
    string? Name = null,
    string? Description = null,
    string? DescriptionVersion = null,
    long? AssigneeId = null,
    long? ProjectId = null,
    long? SectionId = null,
    IReadOnlyList<string>? AddTags = null,
    IReadOnlyList<string>? RemoveTags = null,
    IReadOnlyList<AgentFieldChange>? Fields = null);
