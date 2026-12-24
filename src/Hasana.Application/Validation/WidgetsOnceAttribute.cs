using Hasana.Application.Refusals;
using Hasana.Domain.HomePages;

namespace Hasana.Application.Validation;

/// <summary>The answer is an arrangement of the Home page that names only Widgets there are, each once at most.</summary>
public sealed class WidgetsOnceAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) =>
        value is WidgetArrangement arrangement
        && arrangement.Places.All(place => Enum.IsDefined(place.Kind))
        && arrangement.Places.DistinctBy(place => place.Kind).Count() == arrangement.Places.Count;
}
