namespace Hasana.Infrastructure.Inbox;

/// <summary>What the Inbox items a message stands for have in common.</summary>
internal enum NoticeMessageKind
{
    /// <summary>One item, or several about one task.</summary>
    Single,

    /// <summary>Several of one Inbox group.</summary>
    InboxGroup,

    /// <summary>Several whose Due dates one change moved.</summary>
    MovedDueDates,
}
