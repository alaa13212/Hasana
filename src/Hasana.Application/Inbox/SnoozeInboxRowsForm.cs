using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Inbox;

namespace Hasana.Application.Inbox;

/// <summary>What snoozing rows of the Inbox asks: the rows and for how long.</summary>
public sealed class SnoozeInboxRowsForm : InboxRowsForm
{
    [DefinedValue(Refusal.UnknownSnoozePeriod)]
    public SnoozePeriod Period { get; set; }
}
