using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is at least one day, and every value is a day of the week.</summary>
public sealed class WorkWeekAttribute() : RefusalAttributeBase(Refusal.InvalidWorkWeek)
{
    public override bool IsValid(object? value) =>
        value is IReadOnlyCollection<DayOfWeek> days && days.Count > 0 && days.All(Enum.IsDefined);
}
