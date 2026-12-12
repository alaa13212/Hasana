using Hasana.Domain.Comments;

namespace Hasana.Domain.Inbox;

/// <summary>Something that happened which tells people about it, produced once however many people and channels it reaches.</summary>
public sealed record Notice
{
    public required NoticeKind Kind { get; init; }

    /// <summary>The id of the person whose change produced the notice.</summary>
    public required long ActorId { get; init; }

    public required long TaskId { get; init; }

    public required DateTimeOffset At { get; init; }

    /// <summary>The comment that mentions the recipients or their team, which may not be saved yet; null for an assignment or a mention in the task's description.</summary>
    public Comment? Comment { get; init; }

    /// <summary>The id of the team mentioned; null unless the kind is <see cref="NoticeKind.MentionedYourTeam" />.</summary>
    public long? TeamId { get; init; }
}
