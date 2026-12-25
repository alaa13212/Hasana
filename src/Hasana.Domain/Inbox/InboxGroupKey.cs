using Hasana.Domain.Extensions;
using Hasana.Domain.People;

namespace Hasana.Domain.Inbox;

/// <summary>What the items of an Inbox group have in common beside their recipient: the queue, the kind, who made them, the day, for a Rule its project and for the queue Team intake the Intake's team.</summary>
public readonly record struct InboxGroupKey
{
    public const int MAX_LENGTH = 160;

    private const char SEPARATOR = ':';

    private readonly InboxQueue _queue;
    private readonly NoticeKind _kind;
    private readonly ActorKind _actorKind;
    private readonly long? _makerId;
    private readonly long? _teamId;
    private readonly DateOnly _day;

    /// <summary>The key of <paramref name="item" />, told on <paramref name="day" />, by a Rule of the project with <paramref name="ruleProjectId" /> if by any.</summary>
    public InboxGroupKey(InboxItem item, long? ruleProjectId, DateOnly day)
    {
        _queue = item.Queue;
        _kind = item.Kind;
        _actorKind = item.ActorKind;
        _makerId = item.ActorKind == ActorKind.Rule ? ruleProjectId : item.ActorId;
        _teamId = item.Queue == InboxQueue.TeamIntake ? item.TeamId : null;
        _day = day;
    }

    /// <summary>The key as an Inbox item stores it.</summary>
    public override string ToString() => string.Join(SEPARATOR, _queue, _kind, _actorKind, _makerId?.ToInvariantString(), _teamId?.ToInvariantString(), _day.ToIsoDate());
}
