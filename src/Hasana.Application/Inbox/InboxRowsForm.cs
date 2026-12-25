using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Validation;

namespace Hasana.Application.Inbox;

/// <summary>The rows of the caller's Inbox that a change puts away or back together.</summary>
public class InboxRowsForm
{
    [MaxCount(Refusal.TooManySelected, SelectionLimits.MAX_COUNT)]
    public List<InboxRowPick> Rows { get; set; } = [];
}
