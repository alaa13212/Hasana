using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is a number from 0, or absent.</summary>
public sealed class WeeklyCapacityAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is null || value is decimal and >= 0;
}
