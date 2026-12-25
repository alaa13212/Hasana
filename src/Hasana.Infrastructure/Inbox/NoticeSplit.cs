namespace Hasana.Infrastructure.Inbox;

/// <summary>Which waiting notices go as one message, none when nothing is left to send, and which have nothing left to tell.</summary>
internal readonly record struct NoticeSplit(IReadOnlyList<WaitingNotice> Members, IReadOnlyList<WaitingNotice> Dropped);
