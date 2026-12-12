using Hasana.Domain.Inbox;

namespace Hasana.Application.Inbox;

/// <summary>A queue of the Inbox with how many of its items are new.</summary>
public sealed record InboxQueueSummary(InboxQueue Queue, int NewCount);
