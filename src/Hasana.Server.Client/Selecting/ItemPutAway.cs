using Hasana.Domain.Inbox;

namespace Hasana.Server.Client.Selecting;

/// <summary>What puts the selected items of the Inbox away or back; null for what the view that lists them does not offer.</summary>
public sealed record ItemPutAway
{
    public Func<Task>? ArchiveAsync { get; init; }

    public Func<SnoozePeriod, Task>? SnoozeAsync { get; init; }

    public Func<Task>? RestoreAsync { get; init; }
}
