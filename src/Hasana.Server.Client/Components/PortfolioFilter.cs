using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Domain.Calendar;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Components;

/// <summary>The filter of a portfolio's page, which narrows the projects the page has read.</summary>
public sealed class PortfolioFilter(FilterGroup asked, PortfolioFilterReader reader)
{
    /// <summary>The fields the page offers, in the order its menu lists them.</summary>
    public static readonly IReadOnlyList<FilterField> FIELDS =
    [
        FilterField.ProjectStatus, FilterField.ProjectOwner, FilterField.TargetFinish, FilterField.ProjectLate, FilterField.ProjectTeam, FilterField.ProjectStartDate, FilterField.ProjectName,
    ];

    /// <summary>Whether anything in the filter narrows the projects.</summary>
    public bool IsAsking => asked.AllConditions().Any(IsAsked);

    /// <summary>Whether every project has to meet a condition that asks for completed ones, which then show though they are hidden otherwise.</summary>
    public bool HasCompletedAsked => asked.IsEvery && asked.Conditions.Any(condition => IsAsked(condition) && condition.Operator == FilterOperator.Is && condition.Field switch
    {
        FilterField.ProjectCompleted => !condition.IsNo,
        FilterField.ProjectStatus => PortfolioStandingFilter.KeysOf(PortfolioStanding.Ended).Any(condition.Values.Contains),
        _ => false,
    });

    /// <summary>The Project owners and owning teams of the projects of <paramref name="detail" />, and those of <paramref name="before" />, by name.</summary>
    public static FilterChoices ChoicesOf(PortfolioDetail detail, FilterChoices? before)
    {
        List<PersonSummary> people = detail.Projects.Select(row => row.Facts.Owner).OfType<PersonSummary>().Concat(before?.People ?? []).DistinctBy(person => person.Id).OrderBy(person => person.Name).ToList();
        List<FilterChoice> teams = detail.Projects.Select(FilterChoice.OfOwningTeam).Concat(before?.Teams ?? []).DistinctBy(team => team.Id).OrderBy(team => team.Name).ToList();
        return new FilterChoices(people, teams, [], [], [], [], [], null);
    }

    /// <summary>Whether <paramref name="row" /> is a project the filter lets through.</summary>
    public bool Holds(PortfolioProjectRow row) => Held(asked, condition => IsMetBy(condition, row)) ?? true;

    /// <summary>Whether a project counted by <paramref name="rollup" /> may be one the filter lets through; true where the counts cannot tell.</summary>
    public bool MayHold(PortfolioRollup rollup) => Held(asked, condition => !IsAsked(condition) ? null : condition.Field switch
    {
        FilterField.ProjectLate => condition.IsNo ? rollup.ProjectCount > rollup.LateCount : rollup.LateCount > 0,
        FilterField.ProjectStatus => MayHaveStatus(condition, rollup),
        _ => true,
    }) ?? true;

    private static bool IsAsked(FilterCondition condition) => condition is { IsUnavailable: false, IsUnanswered: false };

    /// <summary>Whether <paramref name="group" /> holds where <paramref name="test" /> tells of each condition, those it answers null for left out; null when nothing is left.</summary>
    private static bool? Held(FilterGroup group, Func<FilterCondition, bool?> test)
    {
        List<bool> parts = group.Conditions.Select(test).Concat(group.Groups.Select(inner => Held(inner, test))).OfType<bool>().ToList();
        return parts.Count == 0 ? null : group.IsAny ? parts.Contains(true) : !parts.Contains(false);
    }

    private static bool MayHaveStatus(FilterCondition condition, PortfolioRollup rollup)
    {
        IReadOnlyList<string> keys = condition.PickedKeys();
        List<PortfolioStanding> counted = PortfolioStatusMix.PARTS.Where(standing => rollup.CountOf(standing) > 0).ToList();
        return condition.Operator == FilterOperator.Is
            ? counted.Any(standing => PortfolioStandingFilter.KeysOf(standing).Any(keys.Contains))
            : counted.Any(standing => !PortfolioStandingFilter.KeysOf(standing).All(keys.Contains)) || rollup.ProjectCount > counted.Sum(rollup.CountOf);
    }

    /// <summary>Whether <paramref name="row" /> meets <paramref name="condition" />; null for one that asks nothing.</summary>
    private bool? IsMetBy(FilterCondition condition, PortfolioProjectRow row)
    {
        if (!IsAsked(condition))
            return null;

        ProjectHeadline headline = row.Headline;
        return condition.Field switch
        {
            FilterField.ProjectStatus => Picks(condition, headline.IsCountedAs(PortfolioStanding.Unsaid) ? [FilterPickExtensions.NONE_KEY] : [headline.Status.Value?.ToString()]),
            FilterField.ProjectOwner => Picks(condition, row.Facts.Owner is { } owner ? [KeyOf(owner.Id), owner.Id == reader.PersonId ? FilterValues.ME : null] : [FilterPickExtensions.NONE_KEY]),
            FilterField.ProjectTeam => Picks(condition, [KeyOf(row.TeamId)]),
            FilterField.ProjectKind => Picks(condition, [headline.Kind.ToString()]),
            FilterField.ProjectLate => headline.IsLate != condition.IsNo,
            FilterField.ProjectCompleted => headline.IsCompleted != condition.IsNo,
            FilterField.TargetFinish => IsOn(condition, headline.TargetFinish),
            FilterField.ProjectStartDate => IsOn(condition, row.Facts.StartDate),
            _ => IsNamed(condition, row.Name),
        };
    }

    /// <summary>Whether <paramref name="date" /> stands as <paramref name="condition" /> asks; null while the calendar its days are counted on is not read.</summary>
    private bool? IsOn(FilterCondition condition, DateOnly? date)
    {
        if (FilterFields.IsUnary(condition.Operator))
            return date is null == (condition.Operator == FilterOperator.IsEmpty);

        if (reader.Calendar is not { } calendar || condition.Date?.RangeIn(calendar) is not { } range)
            return null;

        return condition.Operator switch
        {
            FilterOperator.Before => date < range.From,
            FilterOperator.After => date > range.To,
            FilterOperator.OnOrBefore => date <= range.To,
            FilterOperator.OnOrAfter => date >= range.From,
            _ => date >= range.From && date <= range.To,
        };
    }

    /// <summary>Whether <paramref name="condition" /> asks for one of the <paramref name="keys" /> that a project has, or for none of them when it is negated.</summary>
    private static bool Picks(FilterCondition condition, IReadOnlyList<string?> keys) =>
        condition.PickedKeys().Any(keys.Contains) == (condition.Operator == FilterOperator.Is);

    /// <summary>Whether <paramref name="name" /> has every word <paramref name="condition" /> asks for, or misses one when it is negated; null without words.</summary>
    private static bool? IsNamed(FilterCondition condition, string name)
    {
        if (FilterFields.IsUnary(condition.Operator))
            return name.Length == 0 == (condition.Operator == FilterOperator.IsEmpty);

        string[] words = condition.Values[0].Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return words.Length == 0 ? null : words.All(word => name.HoldsWords(word)) == (condition.Operator == FilterOperator.Contains);
    }

    private static string KeyOf(long id) => id.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Who reads a portfolio's page, whom a filter calls "me", and the calendar its dates are counted on; each null until it is known.</summary>
public readonly record struct PortfolioFilterReader(long? PersonId, WorkingCalendar? Calendar);
