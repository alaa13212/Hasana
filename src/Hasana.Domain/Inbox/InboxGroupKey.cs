using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Rules;

namespace Hasana.Domain.Inbox;

/// <summary>What the items of an Inbox group have in common beside their recipient: the queue, the kind, who made them, the day, for a Rule its project or Intake, unless it is of the recipient's own My Tasks, for Outside requests their Public form, and for the queue Team intake the Intake's team.</summary>
public readonly record struct InboxGroupKey
{
    public const int MAX_LENGTH = 160;

    private const char SEPARATOR = ':';

    /// <summary>Stands before the id of the team whose Intake the Rule is of.</summary>
    private const string INTAKE_PREFIX = "T";

    private readonly InboxQueue _queue;
    private readonly NoticeKind _kind;
    private readonly ActorKind _actorKind;
    private readonly string? _maker;
    private readonly long? _teamId;
    private readonly DateOnly _day;

    /// <summary>The key of <paramref name="item" />, told on <paramref name="day" />, by a Rule of <paramref name="holder" /> if by any.</summary>
    public InboxGroupKey(InboxItem item, RuleHolder? holder, DateOnly day)
    {
        _queue = item.Queue;
        _kind = item.Kind;
        _actorKind = item.ActorKind;
        _maker = item.ActorKind switch
        {
            ActorKind.Rule => holder is { TeamId: { } teamId } ? INTAKE_PREFIX + teamId.ToInvariantString() : holder?.ProjectId?.ToInvariantString(),
            ActorKind.Outside => item.FormId?.ToInvariantString(),
            _ => item.ActorId?.ToInvariantString(),
        };
        _teamId = item.Queue == InboxQueue.TeamIntake ? item.TeamId : null;
        _day = day;
    }

    /// <summary>The key as an Inbox item stores it.</summary>
    public override string ToString() => string.Join(SEPARATOR, _queue, _kind, _actorKind, _maker, _teamId?.ToInvariantString(), _day.ToIsoDate());
}
