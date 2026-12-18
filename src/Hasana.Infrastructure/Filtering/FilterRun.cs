using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Domain.Calendar;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Filtering;

/// <summary>What every condition of one filter is read against.</summary>
internal sealed record FilterRun(ReadScope Scope, long? ProjectId, WorkingCalendar Calendar, IReadOnlyList<long> MyTeamIds)
{
    /// <summary>The ids of the people <paramref name="condition" /> names, <see cref="FilterValues.ME" /> being the reader.</summary>
    public List<long> PeopleOf(FilterCondition condition) =>
        condition.Values.Select(value => value == FilterValues.ME ? Scope.PersonId : long.Parse(value, CultureInfo.InvariantCulture)).Distinct().ToList();

    /// <summary>The ids <paramref name="condition" /> names; for a team, <see cref="FilterValues.ME" /> is every team of the reader.</summary>
    public List<long> IdsOf(FilterCondition condition)
    {
        if (condition.Field is not (FilterField.AssigneeTeam or FilterField.Intake))
            return PeopleOf(condition);

        return condition.Values.SelectMany(value => value == FilterValues.ME ? MyTeamIds : [long.Parse(value, CultureInfo.InvariantCulture)]).Distinct().ToList();
    }
}
