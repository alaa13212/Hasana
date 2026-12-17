using Hasana.Application.Refusals;
using Hasana.Domain.Organisations;

namespace Hasana.Application.Validation;

/// <summary>The answer is absent, or no colour at all, or a colour that reads against the page background of its mode.</summary>
public sealed class ReadableColourAttribute(ColourMode mode, Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => BrandColour.Parse(value as string) is not { } colour || colour.IsReadableIn(mode);
}
