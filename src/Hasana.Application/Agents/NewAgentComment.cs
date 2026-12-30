using System.ComponentModel;

namespace Hasana.Application.Agents;

/// <summary>
///     What an agent commenting asks: the task or the Status update it is on, exactly one of them, the comment as Markdown, and, on a
///     task, its files and links.
/// </summary>
public sealed record NewAgentComment(
    [property: Description("The task to comment on. Exactly one of taskId and statusUpdateId is required.")]
    long? TaskId = null,
    [property: Description("The comment as Markdown. May be left out when something is attached.")]
    string? Body = null,
    [property: Description("Files to attach, on a task only.")]
    IReadOnlyList<AgentFile>? Files = null,
    [property: Description("http or https links to attach, on a task only.")]
    IReadOnlyList<AgentLink>? Links = null,
    [property: Description("The Status update to comment on, in words only. Exactly one of taskId and statusUpdateId is required.")]
    long? StatusUpdateId = null);
