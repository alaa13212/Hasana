using Hasana.Application.Refusals;
using Hasana.Domain.Capacity;

namespace Hasana.Application.Validation;

/// <summary>The answer is a number from 0 up to <see cref="WeeklyCapacityMeasure.MAX_VALUE" />, or absent.</summary>
public sealed class WeeklyCapacityAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is null || value is decimal and >= 0 and <= WeeklyCapacityMeasure.MAX_VALUE;
}
