using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Domain.Calendar;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Filtering;

/// <summary>What every condition of one filter is read against.</summary>
internal sealed record FilterRun(ReadScope Scope, long? ProjectId, WorkingCalendar Calendar, IReadOnlyList<long> MyTeamIds)
{
    /// <summary>A second reader, as <see cref="FilterRequest.AlsoReadBy" />; null for none.</summary>
    public ReadScope? AlsoReadBy { get; init; }

    /// <summary>Everyone who must be allowed to read what a condition looks at.</summary>
    public IReadOnlyList<ReadScope> Readers => AlsoReadBy is { } other ? [Scope, other] : [Scope];

    /// <summary>The ids of the people <paramref name="condition" /> names, <see cref="FilterValues.ME" /> being the reader.</summary>
    public List<long> PeopleOf(FilterCondition condition) => condition.Values.Select(IdOf).Distinct().ToList();

    /// <summary>The ids <paramref name="condition" /> names; for a team, <see cref="FilterValues.ME" /> is every team of the reader.</summary>
    public List<long> IdsOf(FilterCondition condition)
    {
        if (FilterFields.ShapeOf(condition).ValueType != FilterValueType.Team)
            return PeopleOf(condition);

        return condition.Values.SelectMany(value => value == FilterValues.ME ? MyTeamIds : [IdOf(value)]).Distinct().ToList();
    }

    private long IdOf(string value) => value == FilterValues.ME ? Scope.PersonId : long.Parse(value, CultureInfo.InvariantCulture);
}
