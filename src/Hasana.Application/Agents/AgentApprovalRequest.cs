using System.ComponentModel;

namespace Hasana.Application.Agents;

/// <summary>What an agent asking for the approval of Expected deliverables asks.</summary>
public sealed record AgentApprovalRequest(
    [property: Description("The task.")]
    long TaskId,
    [property: Description("The expected deliverables to ask approval of, 1 to 20; those left out stay as they are.")]
    IReadOnlyList<AgentApprovalItem> Items,
    [property: Description("Words to the reviewers, such as what to look at.")]
    string? Note = null);

/// <summary>One Expected deliverable an agent asks the approval of, with the work and who is asked.</summary>
public sealed record AgentApprovalItem(
    [property: Description("The id of the expected deliverable, as get_task gives it.")]
    long ExpectedId,
    [property: Description("The link, for a kind that carries one; left out for one sent back, it keeps the link it has.")]
    string? Link = null,
    [property: Description("The files, for a kind that carries them, each its name and Base64 content.")]
    IReadOnlyList<AgentFile>? Files = null,
    [property: Description("The address of the GitHub pull request, for a kind that carries one; GitHub decides it, so nobody is named.")]
    string? PullRequestUrl = null,
    [property: Description("The people asked instead of approverNow. Needed, or teamId, when that is null or the person you act for.")]
    IReadOnlyList<long>? ReviewerIds = null,
    [property: Description("The team asked instead, whose lead or Dispatcher routes it to a teammate.")]
    long? TeamId = null)
{
    /// <summary>Whether it names who is asked.</summary>
    public bool IsAskedOfNamed => TeamId is not null || ReviewerIds is { Count: > 0 };
}
