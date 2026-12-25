using Hasana.Domain.People;

namespace Hasana.Domain.Inbox;

/// <summary>What Inbox items of one recipient that go as one message with a count have in common: their Inbox group or, for moved Due dates, the change that moved them, who made it and what it did to them.</summary>
public readonly record struct SharedMessageKey
{
    // ReSharper disable NotAccessedField.Local, PrivateFieldCanBeConvertedToLocalVariable -- comparing two keys reads them.
    private readonly string? _groupKey;
    private readonly int _groupNumber;
    private readonly Guid? _causeId;
    private readonly NoticeKind _kind;
    private readonly ActorKind _actorKind;
    private readonly long? _actorId;
    private readonly long? _ruleId;
    // ReSharper restore NotAccessedField.Local, PrivateFieldCanBeConvertedToLocalVariable

    private SharedMessageKey(InboxItem item)
    {
        _kind = item.Kind;
        if (item.GroupKey is not null)
        {
            _groupKey = item.GroupKey;
            _groupNumber = item.GroupNumber;
            return;
        }

        if (_kind == NoticeKind.DueDatePassedRequested)
            _kind = NoticeKind.DueDateChanged;

        _causeId = item.CauseId;
        _actorKind = item.ActorKind;
        _actorId = item.ActorId;
        _ruleId = item.RuleId;
    }

    /// <summary>The key of <paramref name="item" />; null for one that never shares a message with items about other tasks.</summary>
    public static SharedMessageKey? Of(InboxItem item) =>
        item.GroupKey is not null || item.CauseId is not null && NoticeFacts.Of(item.Kind).IsDueDateMove ? new SharedMessageKey(item) : null;
}
