using Hasana.Application.People;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>A value set for a goal by hand: how much, by whom and when.</summary>
public sealed record GoalValueRow(long Id, GoalAmount Amount, PersonSummary Person, DateTimeOffset At)
{
    /// <summary>The row of <paramref name="value" />, whose person is loaded.</summary>
    public static GoalValueRow From(GoalValue value) => new(value.Id, value.Amount, PersonSummary.From(value.Person), value.At);
}
