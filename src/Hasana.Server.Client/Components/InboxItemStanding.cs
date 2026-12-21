namespace Hasana.Server.Client.Components;

/// <summary>Where what an Inbox item asks of the person stands now: the date it is wanted by, if known, and whether it no longer waits for them.</summary>
public readonly record struct InboxItemStanding(DateOnly? DueDate = null, bool IsRequestedDate = false, bool IsSettled = false);
