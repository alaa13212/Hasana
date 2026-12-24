using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.HomePages;

namespace Hasana.Application.HomePages;

/// <summary>What changing one Widget of one's own Home page asks: which Widget.</summary>
public class WidgetForm
{
    [DefinedValue(Refusal.UnknownWidget)]
    public WidgetKind Kind { get; set; }
}
