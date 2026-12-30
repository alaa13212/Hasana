using System.ComponentModel;
using System.Text.Json.Serialization;

namespace Hasana.Application.Agents;

/// <summary>What an agent updating a task, or the tasks of <c>TaskIds</c>, asks: exactly one of <c>TaskId</c> and <c>TaskIds</c> is given, and several tasks take only an assignee with a Due date, a section, tags and field values. What it leaves out stays. <c>SectionId</c> 0 means no section, and <c>TeamId</c> is only to be refused: an agent cannot hand a task to another team. <c>AddRelatedTaskIds</c> and <c>RemoveRelatedLinkIds</c> (the <c>LinkId</c> of a related task) relate and unrelate tasks as the person could; <c>IsMilestone</c> marks the task a Milestone or makes it an ordinary task again; <c>DueDate</c> is only for tasks <c>AssigneeId</c> takes out of an Intake.</summary>
public sealed record AgentTaskUpdate(
    [property: Description(AgentTaskText.ONE)]
    long? TaskId = null,
    [property: Description("A new name.")]
    string? Name = null,
    [property: Description("A new description as Markdown, in place of the whole old one.")]
    string? Description = null,
    [property: Description("The person to assign.")]
    long? AssigneeId = null,
    [property: Description("The task's own team; another one is refused.")]
    long? TeamId = null,
    [property: Description("The project sectionId is in, when the tasks are in several.")]
    long? ProjectId = null,
    [property: Description("The section to move to; 0 for no section.")]
    long? SectionId = null,
    [property: Description("The names of tags to add.")]
    IReadOnlyList<string>? AddTags = null,
    [property: Description("The names of tags to take off.")]
    IReadOnlyList<string>? RemoveTags = null,
    [property: Description("Custom field values to set: a fieldId, and by its kind text, number, option, date (yyyy-MM-dd) or duration in hours and minutes, such as 1h 30m; none of them clears it.")]
    IReadOnlyList<AgentTaskFieldChange>? Fields = null,
    [property: Description("Tasks to relate it to.")]
    IReadOnlyList<long>? AddRelatedTaskIds = null,
    [property: Description("The linkIds of related tasks to unrelate.")]
    IReadOnlyList<long>? RemoveRelatedLinkIds = null,
    [property: Description("How it repeats; no kind stops the Repeat.")]
    AgentRepeat? Repeat = null,
    [property: Description("Whether it is a Milestone.")]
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
