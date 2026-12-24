using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is an hour of the day, from 0 to 23.</summary>
public sealed class HourOfDayAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    /// <summary>The hours of a day.</summary>
    public const int HOURS = 24;

    public override bool IsValid(object? value) => value is >= 0 and < HOURS;
}
