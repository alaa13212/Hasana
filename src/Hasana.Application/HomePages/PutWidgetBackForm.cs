using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.HomePages;

namespace Hasana.Application.HomePages;

/// <summary>What undoing the removal of a Widget asks besides which: the arrangement that held it.</summary>
public sealed class PutWidgetBackForm : WidgetForm
{
    [WidgetsOnce(Refusal.UnknownWidget)]
    public WidgetArrangement Earlier { get; set; } = WidgetArrangement.START;
}
