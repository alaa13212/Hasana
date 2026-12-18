namespace Hasana.Domain.Inbox;

/// <summary>What a notice's recipient is to its task.</summary>
public readonly record struct NoticeStake(bool IsRequester, bool IsAssignee);
