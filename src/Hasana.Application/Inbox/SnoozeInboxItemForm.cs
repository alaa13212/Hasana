using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Inbox;

namespace Hasana.Application.Inbox;

/// <summary>What snoozing an Inbox item asks: the item and for how long.</summary>
public sealed class SnoozeInboxItemForm
{
    public long ItemId { get; set; }

    [DefinedValue(Refusal.UnknownSnoozePeriod)]
    public SnoozePeriod Period { get; set; }
}
