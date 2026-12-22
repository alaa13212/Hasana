namespace Hasana.Application.Inbox;

/// <summary>Where what an Inbox item asks of the person stands now: the date it is wanted by, if any, how many further requests in the same item still wait, and whether it no longer waits for them.</summary>
public readonly record struct InboxItemStanding(DateOnly? DueDate = null, bool IsRequestedDate = false, bool IsSettled = false, int MoreCount = 0);
