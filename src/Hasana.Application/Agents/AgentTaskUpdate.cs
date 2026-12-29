using System.ComponentModel;
using System.Text.Json.Serialization;

namespace Hasana.Application.Agents;

/// <summary>What an agent updating a task, or the tasks of <c>TaskIds</c>, asks: exactly one of <c>TaskId</c> and <c>TaskIds</c> is given, and several tasks take only an assignee with a Due date, a section, tags and field values. What it leaves out stays. <c>SectionId</c> 0 means no section, and <c>TeamId</c> is only to be refused: an agent cannot hand a task to another team. <c>AddRelatedTaskIds</c> and <c>RemoveRelatedLinkIds</c> (the <c>LinkId</c> of a related task) relate and unrelate tasks as the person could; <c>IsMilestone</c> marks the task a Milestone or makes it an ordinary task again; <c>DueDate</c> is only for tasks <c>AssigneeId</c> takes out of an Intake.</summary>
public sealed record AgentTaskUpdate(
    [property: Description(AgentTaskText.ONE)]
    long? TaskId = null,
    string? Name = null,
    string? Description = null,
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
    bool? IsMilestone = null,
    [property: Description(AgentTaskText.SEVERAL)]
    IReadOnlyList<long>? TaskIds = null,
    [property: Description("The Due date of the tasks that assigneeId takes out of an Intake, required for them and refused for any other; change_dates moves the dates of other tasks.")]
    DateOnly? DueDate = null)
{
    /// <summary>The most entries each of <c>AddTags</c>, <c>RemoveTags</c> and <c>Fields</c> takes for several tasks.</summary>
    public const int MAX_CHANGES_OF_SEVERAL = 10;

    /// <summary>Whether it asks for a change that only one task at a time takes.</summary>
    [JsonIgnore]
    public bool IsForOneTaskOnly => Name is not null || Description is not null || AddRelatedTaskIds is { Count: > 0 } || RemoveRelatedLinkIds is { Count: > 0 } || Repeat is not null || IsMilestone is not null;
}
