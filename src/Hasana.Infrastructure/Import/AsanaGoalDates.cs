using System.Text.Json.Nodes;
using Hasana.Domain.Goals;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>The first and last day Asana gives a goal, the first null when it gives none before the last.</summary>
internal readonly record struct AsanaGoalDates(DateOnly? StartsOn, DateOnly EndsOn)
{
    /// <summary>The dates of the goal <paramref name="record" />: its own, else those of its time period; null when it has no last day.</summary>
    public static AsanaGoalDates? Of(JsonObject record)
    {
        JsonNode? period = record["time_period"];
        DateOnly? periodEnd = period?["end_on"].AsDay();
        if ((record["due_on"].AsDay() ?? periodEnd) is not { } endsOn)
            return null;

        DateOnly? startsOn = record["start_on"].AsDay() ?? (endsOn == periodEnd ? period!["start_on"].AsDay() : null);
        return new AsanaGoalDates(startsOn <= endsOn ? startsOn : null, endsOn);
    }

    /// <summary>The Goal period of the dates while goal years start in <paramref name="yearStartMonth" />, from the first day of the goal year of the last one when they have no first.</summary>
    public GoalPeriod ToPeriod(int yearStartMonth) => GoalPeriod.Between(StartsOn ?? GoalYear.Of(EndsOn, yearStartMonth).StartsOn, EndsOn).NamedInYearsFrom(yearStartMonth);
}
