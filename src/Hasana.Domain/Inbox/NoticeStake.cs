namespace Hasana.Domain.Inbox;

/// <summary>What a notice's recipient is to its task.</summary>
[Flags]
public enum NoticeStake
{
    None = 0,
    Requester = 1,
    Assignee = 2,
}
