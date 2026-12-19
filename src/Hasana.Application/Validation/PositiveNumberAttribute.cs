using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is a whole number of at least 1 and at most <see cref="Max" />, or absent.</summary>
public sealed class PositiveNumberAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    /// <summary>The largest number allowed.</summary>
    public int Max { get; init; } = int.MaxValue;

    public override bool IsValid(object? value) => value is null || value is int number && number > 0 && number <= Max;
}
