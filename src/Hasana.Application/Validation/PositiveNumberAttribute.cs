using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is a whole number of at least 1, or absent.</summary>
public sealed class PositiveNumberAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is null || value is int and > 0;
}
