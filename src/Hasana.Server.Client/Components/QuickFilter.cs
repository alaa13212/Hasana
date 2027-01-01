using Hasana.Application.Filtering;

namespace Hasana.Server.Client.Components;

/// <summary>Conditions a page puts on and takes off with one press.</summary>
/// <param name="Key">What the button's id and words are made from.</param>
/// <param name="Conditions">The conditions, all of which have to hold.</param>
public sealed record QuickFilter(string Key, IReadOnlyList<FilterCondition> Conditions)
{
    private static readonly QuickFilter MINE = new("Mine", [new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [FilterValues.ME] }]);
    private static readonly QuickFilter YOUR_MOVE = new("YourMove", ReadyFilters.Of(ReadyFilter.WaitingOnMe).Conditions);
    private static readonly QuickFilter LATE = new("Late", ReadyFilters.Of(ReadyFilter.Late).Conditions);
    private static readonly QuickFilter DUE_THIS_WEEK = new("DueThisWeek", [DueIn(RelativeDay.ThisWeek)]);

    /// <summary>Those of My Tasks.</summary>
    public static IReadOnlyList<QuickFilter> OfMyTasks { get; } =
        [YOUR_MOVE, new("WaitingOnOthers", ReadyFilters.WaitingOnOthers().Conditions), LATE, DUE_THIS_WEEK, new("DueNextWeek", [DueIn(RelativeDay.NextWeek)])];

    /// <summary>Those of the tasks of a project or team.</summary>
    public static IReadOnlyList<QuickFilter> OfSharedTasks { get; } =
    [
        MINE,
        YOUR_MOVE,
        LATE,
        DUE_THIS_WEEK,
        new("Unassigned", [new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.Is, HasNone = true }]),
    ];

    /// <summary>Those of the tasks of the whole workspace.</summary>
    public static IReadOnlyList<QuickFilter> OfSearch { get; } =
    [
        MINE,
        YOUR_MOVE,
        LATE,
        DUE_THIS_WEEK,
        new("RequestedByMe", ReadyFilters.Of(ReadyFilter.RequestedByMe).Conditions),
        new("InMyTeamsIntake", ReadyFilters.Of(ReadyFilter.InMyTeamsIntake).Conditions),
        new("StaleApprovals", ReadyFilters.Of(ReadyFilter.StaleApprovals).Conditions),
    ];

    /// <summary>Whether <paramref name="filter" /> holds every condition for each task it lets through.</summary>
    public bool IsOnIn(FilterGroup? filter) => filter is { IsEvery: true } && Conditions.All(condition => filter.Conditions.Exists(condition.AsksSameAs));

    /// <summary><paramref name="filter" /> without the conditions; null when nothing is left.</summary>
    public FilterGroup? TakenOff(FilterGroup filter)
    {
        FilterGroup rest = new() { Of = filter.Of, IsAny = filter.IsAny, Conditions = filter.Conditions.Where(condition => !Conditions.Any(condition.AsksSameAs)).ToList(), Groups = filter.Groups };
        return rest.IsEmpty ? null : rest;
    }

    /// <summary><paramref name="filter" /> with the conditions, in place of those on the same fields and of the <paramref name="others" /> on one of them.</summary>
    public FilterGroup PutOn(FilterGroup? filter, IReadOnlyList<QuickFilter> others)
    {
        FilterGroup? rest = others.Where(other => other.IsOnIn(filter) && other.Conditions.Any(IsOnFieldOfThese)).Aggregate(filter, (left, other) => left is null ? null : other.TakenOff(left));
        if (rest is { IsEvery: true })
            rest = new FilterGroup { Of = rest.Of, Conditions = rest.Conditions.Where(condition => !IsOnFieldOfThese(condition)).ToList(), Groups = rest.Groups };

        return (rest ?? new FilterGroup()).With(Conditions.Select(condition => condition.Copy()).ToList());
    }

    private bool IsOnFieldOfThese(FilterCondition condition) => Conditions.Any(condition.IsOnFieldOf);

    private static FilterCondition DueIn(RelativeDay period) => new() { Field = FilterField.DueDate, Operator = FilterOperator.Is, Date = new FilterDate { Kind = period } };
}
