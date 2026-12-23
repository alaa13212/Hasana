using Hasana.Domain.Agents;
using Hasana.Domain.Comments;
using Hasana.Domain.Reviews;

namespace Hasana.Domain.Inbox;

/// <summary>Something that happened which tells people about it, produced once however many people and channels it reaches.</summary>
public sealed record Notice
{
    public required NoticeKind Kind { get; init; }

    /// <summary>The id of the person whose change produced the notice, for a departure the one who left, for a passed triage target the task's requester or first recipient, for an infected file whoever uploaded it, for an ended crawl or a mapping that awaits sign-off whoever started it, for a row sent back the signer, for a reminder of a date the round's Author, for a Status update due or late the Project owner or else the first recipient, or for a passed Target finish whoever made it passed or else the Project owner or the first recipient.</summary>
    public required long ActorId { get; init; }

    /// <summary>Whether the actor's agent made the change for them.</summary>
    public bool IsByAgent { get; init; }

    /// <summary>The task the notice is about; null for a notice about a new connection, a departure or a crawl.</summary>
    public long? TaskId { get; init; }

    /// <summary>The id of the task's Requester when the notice was produced; null for none.</summary>
    public long? RequesterId { get; init; }

    /// <summary>The id of the task's assignee when the notice was produced; null for none.</summary>
    public long? AssigneeId { get; init; }

    /// <summary>The new connection the notice is about, which may not be saved yet; null for any other kind.</summary>
    public AgentConnection? AgentConnection { get; init; }

    public required DateTimeOffset At { get; init; }

    /// <summary>The comment that mentions the recipients or their team, which may not be saved yet; null for an assignment or a mention in the task's description.</summary>
    public Comment? Comment { get; init; }

    /// <summary>The id of the team mentioned, whose Intake the task landed in, whose triage target passed, asked to review or decide, or that was left; null for any other kind.</summary>
    public long? TeamId { get; init; }

    /// <summary>The name of the file found to hold malware; null for any other kind.</summary>
    public string? FileName { get; init; }

    /// <summary>How many items Asana did not share with a finished crawl; null when it shared all and for any other kind.</summary>
    public int? RefusedItems { get; init; }

    /// <summary>How many rows of the Asana project mapping await the recipient; null for any other kind.</summary>
    public int? MappingRows { get; init; }

    /// <summary>The id of the Asana project whose row was sent back; null for any other kind.</summary>
    public long? AsanaProjectId { get; init; }

    /// <summary>The id of the project the recipient was named owner or added a member of or given access to, whose description mentions the recipients, whose Status update is due or late, or which passed its Target finish; null for any other kind.</summary>
    public long? ProjectId { get; init; }

    /// <summary>The id of the portfolio the recipient was added a member of or given access to; null for any other kind.</summary>
    public long? PortfolioId { get; init; }

    /// <summary>The id of the goal the recipient was named owner of or whose description mentions the recipients; null for any other kind.</summary>
    public long? GoalId { get; init; }

    /// <summary>The id of the Access request the notice is about; null for any other kind.</summary>
    public long? AccessRequestId { get; init; }

    /// <summary>The Review rounds the notice is about, which may not be saved yet; empty for any other kind.</summary>
    public IReadOnlyList<ReviewRound> ReviewRounds { get; init; } = [];

    /// <summary>The Decision rounds the notice is about, which may not be saved yet; empty for any other kind.</summary>
    public IReadOnlyList<DecisionRound> DecisionRounds { get; init; } = [];

    /// <summary>What the person with <paramref name="personId" /> is to the task the notice is about.</summary>
    public NoticeStake StakeOf(long personId) =>
        (RequesterId == personId ? NoticeStake.Requester : NoticeStake.None) | (AssigneeId == personId ? NoticeStake.Assignee : NoticeStake.None);
}
