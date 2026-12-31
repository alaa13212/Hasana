using System.ComponentModel;

namespace Hasana.Application.Agents;

/// <summary>What an agent hands one Expected deliverable over as: at most one of a link, a file, an attachment and a deliverable, and none of them for one without a kind.</summary>
public sealed record AgentHandOver(
    [property: Description("The task.")]
    long TaskId,
    [property: Description("The id of the expected deliverable, as get_task gives it.")]
    long ExpectedId,
    [property: Description("An http or https link, which is attached to the task.")]
    AgentLink? Link = null,
    [property: Description("A file, its name and Base64 content, which is attached to the task.")]
    AgentFile? File = null,
    [property: Description("The id of an attachment that is on the task itself already.")]
    long? AttachmentId = null,
    [property: Description("The id of a deliverable of the task's review, as get_task gives it, that no expected deliverable stands as yet.")]
    long? DeliverableId = null)
{
    /// <summary>Whether it names more than one thing to hand over.</summary>
    public bool IsUnclear => new object?[] { Link, File, AttachmentId, DeliverableId }.Count(work => work is not null) > 1;
}
