using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is a whole number from 0 to <paramref name="max" />, or absent.</summary>
public sealed class CountUpToAttribute(Refusal refusal, int max) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is null || value is int number && number >= 0 && number <= max;
}
