namespace Hasana.Application.Inbox;

/// <summary>Where what an Inbox item asks of the person stands now: the date it is wanted by, if any, how many further requests in the same item still wait, and whether it no longer waits for them.</summary>
public readonly record struct InboxItemStanding(DateOnly? DueDate = null, bool IsRequestedDate = false, bool IsSettled = false, int MoreCount = 0)
{
    /// <summary>An item that waits for the person no longer.</summary>
    public static readonly InboxItemStanding SETTLED = new(IsSettled: true);

    /// <summary>An item wanted by <paramref name="dueDate" />, null for no date, with <paramref name="moreCount" /> further requests waiting.</summary>
    public static InboxItemStanding DueOn(DateOnly? dueDate, int moreCount) => new(dueDate, MoreCount: moreCount);

    /// <summary>An item whose Requester asked for <paramref name="requestedDate" />; null for no date.</summary>
    public static InboxItemStanding RequestedFor(DateOnly? requestedDate) => new(requestedDate, IsRequestedDate: true);
}
