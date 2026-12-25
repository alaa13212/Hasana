using Hasana.Application.Appreciations;
using Hasana.Application.Likes;

namespace Hasana.Application.Agents;

/// <summary>What is read beside a task a search found to list it for an agent; each part is null where the task has none, or where it was not read.</summary>
/// <param name="Section">The section the task sits in on its project's page.</param>
public sealed record AgentTaskReadout(string? Assignee, DateOnly? DueDate, DateOnly? StartDate, string? Section)
{
    /// <summary>Nothing read beside the task.</summary>
    public static readonly AgentTaskReadout NONE = new(Assignee: null, DueDate: null, StartDate: null, Section: null);

    /// <summary>The Likes of the task.</summary>
    public LikesView? Likes { get; init; }

    /// <summary>The Appreciations of the task, in the order they were given.</summary>
    public IEnumerable<GivenAppreciation>? Appreciations { get; init; }
}
