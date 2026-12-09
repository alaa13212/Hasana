using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is a whole number of at least 1.</summary>
public sealed class PositiveNumberAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is int number && number > 0;
}
