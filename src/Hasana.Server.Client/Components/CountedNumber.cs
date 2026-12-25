using Hasana.Application.Filtering;
using Hasana.Application.HomePages;
using Hasana.Application.Search;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Components;

/// <summary>A number a Widget shows: what it counts, how many there are, and the address that lists them.</summary>
public sealed record CountedNumber(string Key, string Label, int Count, string Href)
{
    private const string LATE_KEY = "late";

    /// <summary>Whether it counts late work and there is some.</summary>
    public bool IsLate => Key == LATE_KEY && Count > 0;

    /// <summary>The numbers of a person's own work, in the order they are shown.</summary>
    public static IReadOnlyList<CountedNumber> ListOf(MyNumbers numbers, IStringLocalizer<Strings> localizer) =>
    [
        new("open", localizer["NumberOpen"], numbers.OpenCount, MyTasksPage.ROUTE),
        new(LATE_KEY, localizer["NumberLate"], numbers.LateCount, SearchOf(NumberFilters.MyLate())),
        new("completed", localizer["NumberCompleted", NumberFilters.COMPLETED_DAYS], numbers.CompletedCount, SearchOf(NumberFilters.MyCompleted())),
        new("owed", localizer["NumberOwed"], numbers.OwedCount, SearchOf(NumberFilters.OwedByMe())),
        new("waiting", localizer["NumberWaiting"], numbers.WaitingCount, SearchOf(ReadyFilters.WaitingOnOthers())),
    ];

    /// <summary>The numbers of a team, in the order they are shown.</summary>
    public static IReadOnlyList<CountedNumber> ListOf(TeamNumbers team, IStringLocalizer<Strings> localizer) =>
    [
        new("open", localizer["NumberOpen"], team.OpenCount, SearchOf(NumberFilters.OpenOf(team.TeamId))),
        new(LATE_KEY, localizer["NumberLate"], team.LateCount, SearchOf(NumberFilters.LateOf(team.TeamId))),
        new("completed", localizer["NumberCompleted", NumberFilters.COMPLETED_DAYS], team.CompletedCount, SearchOf(NumberFilters.CompletedOf(team.TeamId))),
        new("intake", localizer["NumberInIntake"], team.InIntakeCount, SearchOf(NumberFilters.InIntakeOf(team.TeamId))),
        new("review", localizer["NumberUnderReview"], team.UnderReviewCount, SearchOf(NumberFilters.UnderReviewOf(team.TeamId))),
        new("projects", localizer["NumberActiveProjects"], team.ActiveProjectCount, SearchOf(NumberFilters.ActiveProjectsOf(team.TeamId))),
    ];

    private static string SearchOf(FilterGroup filter) => SearchAddress.Write(new SearchQuery(string.Empty, filter));
}
