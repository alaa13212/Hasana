using Hasana.Application.People;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>A value of a goal: how much, when, and who set it; null for the one kept each day for an automatic goal and for one an import brought.</summary>
public sealed record GoalValueRow(long Id, GoalAmount Amount, PersonSummary? Person, DateTimeOffset At)
{
    /// <summary>Whether an import brought the value.</summary>
    public bool IsImported { get; init; }

    /// <summary>The row of <paramref name="value" />, whose person is loaded when it has one.</summary>
    public static GoalValueRow From(GoalValue value) => new(value.Id, value.Amount, value.Person is null ? null : PersonSummary.From(value.Person), value.At) { IsImported = value is { PersonId: null, Day: null } };
}
