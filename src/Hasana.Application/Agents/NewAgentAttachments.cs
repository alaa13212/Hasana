using System.ComponentModel;

namespace Hasana.Application.Agents;

/// <summary>What an agent attaching to a task or a waiting review round asks.</summary>
/// <param name="DeliverableId">The deliverable whose waiting round gets them; none for the task itself.</param>
/// <param name="Round">The number of the round, as <c>get_task</c> shows it, for a deliverable.</param>
public sealed record NewAgentAttachments(
    [property: Description("The task to attach to.")]
    long TaskId,
    [property: Description("The deliverable whose waiting review round gets them; none for the task itself.")]
    long? DeliverableId = null,
    [property: Description("The number of that round. Needed with deliverableId.")]
    int? Round = null,
    [property: Description("Files to attach, each its name and Base64 content.")]
    IReadOnlyList<AgentFile>? Files = null,
    [property: Description("http or https links to attach.")]
    IReadOnlyList<AgentLink>? Links = null);
