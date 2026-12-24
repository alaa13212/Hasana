using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.HomePages;

namespace Hasana.Application.HomePages;

/// <summary>What undoing a reset of one's own Home page asks: the arrangement the page had before it.</summary>
public sealed class UndoHomePageResetForm
{
    [WidgetsOnce(Refusal.UnknownWidget)]
    public WidgetArrangement Earlier { get; set; } = WidgetArrangement.START;
}
