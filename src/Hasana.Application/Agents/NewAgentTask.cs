using System.ComponentModel;
using System.Text.Json.Serialization;

namespace Hasana.Application.Agents;

/// <summary>What an agent creating a task asks; <c>RequestToTeamId</c> asks that team for the work, so the task waits in its Intake; <c>DueDate</c> and <c>StartDate</c> plan its dates, <c>Repeat</c> makes it repeat from its Due date, and <c>IsMilestone</c> marks it a Milestone of its Delivery project, whose <c>DueDate</c> is then a plain date. With <c>TemplateId</c> the task is made from that Task template of the project, which takes only a <c>Name</c> and <c>SectionId</c> beside it.</summary>
public sealed record NewAgentTask(
    [property: Description("The project the task goes in.")]
    long ProjectId,
    [property: Description("What the task is called.")]
    string Name,
    [property: Description("The section of the project it goes in.")]
    long? SectionId = null,
    [property: Description("The description as Markdown.")]
    string? Description = null,
    [property: Description("The team to ask for the work; the task then waits in its Intake.")]
    long? RequestToTeamId = null,
    [property: Description("Files to attach, each its name and Base64 content.")]
    IReadOnlyList<AgentFile>? Files = null,
    [property: Description("http or https links to attach.")]
    IReadOnlyList<AgentLink>? Links = null,
    [property: Description("The Due date.")]
    DateOnly? DueDate = null,
    [property: Description("The Start date, on or before the Due date.")]
    DateOnly? StartDate = null,
    [property: Description("How it repeats from its Due date.")]
    AgentRepeat? Repeat = null,
    [property: Description("Whether it is a Milestone of its Delivery project.")]
    bool IsMilestone = false,
    [property: Description("The Task template to make it from, which takes only projectId, name and sectionId beside it.")]
    long? TemplateId = null)
{
    /// <summary>Whether it asks for something a Task template sets.</summary>
    [JsonIgnore]
    public bool HasPartOfTemplate => !string.IsNullOrWhiteSpace(Description) || RequestToTeamId is not null || Files is { Count: > 0 } || Links is { Count: > 0 }
                                     || DueDate is not null || StartDate is not null || Repeat is not null || IsMilestone;
}
