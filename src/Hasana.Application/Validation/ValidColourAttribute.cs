using Hasana.Application.Refusals;
using Hasana.Domain.Organisations;

namespace Hasana.Application.Validation;

/// <summary>The answer is absent or a colour written as <c>#rrggbb</c>.</summary>
public sealed class ValidColourAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is null or "" || BrandColour.Parse(value as string) is not null;
}
