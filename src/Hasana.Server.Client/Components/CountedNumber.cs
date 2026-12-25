using Hasana.Application.Filtering;
using Hasana.Application.HomePages;
using Hasana.Application.Search;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Components;

/// <summary>A number a Widget shows: what it counts, how many there are, and the address that lists them.</summary>
public sealed record CountedNumber(NumberKind Kind, string Label, int Count, string Href)
{
    /// <summary>Whether it counts late work and there is some.</summary>
    public bool IsLate => Kind == NumberKind.Late && Count > 0;

    /// <summary>The numbers of a person's own work, in the order they are shown.</summary>
    public static IReadOnlyList<CountedNumber> ListOf(MyNumbers numbers, IStringLocalizer<Strings> localizer) =>
    [
        new(NumberKind.Open, localizer["NumberOpen"], numbers.OpenCount, MyTasksPage.ROUTE),
        new(NumberKind.Late, localizer["NumberLate"], numbers.LateCount, SearchOf(NumberFilters.MyLate())),
        new(NumberKind.Completed, localizer["NumberCompleted", NumberFilters.COMPLETED_DAYS], numbers.CompletedCount, SearchOf(NumberFilters.MyCompleted())),
        new(NumberKind.Owed, localizer["NumberOwed"], numbers.OwedCount, SearchOf(NumberFilters.OwedByMe())),
        new(NumberKind.Waiting, localizer["NumberWaiting"], numbers.WaitingCount, SearchOf(ReadyFilters.WaitingOnOthers())),
    ];

    /// <summary>The numbers of a team, in the order they are shown.</summary>
    public static IReadOnlyList<CountedNumber> ListOf(TeamNumbers team, IStringLocalizer<Strings> localizer) =>
    [
        new(NumberKind.Open, localizer["NumberOpen"], team.OpenCount, SearchOf(NumberFilters.OpenOf(team.TeamId))),
        new(NumberKind.Late, localizer["NumberLate"], team.LateCount, SearchOf(NumberFilters.LateOf(team.TeamId))),
        new(NumberKind.Completed, localizer["NumberCompleted", NumberFilters.COMPLETED_DAYS], team.CompletedCount, SearchOf(NumberFilters.CompletedOf(team.TeamId))),
        new(NumberKind.Intake, localizer["NumberInIntake"], team.InIntakeCount, SearchOf(NumberFilters.InIntakeOf(team.TeamId))),
        new(NumberKind.Review, localizer["NumberUnderReview"], team.UnderReviewCount, SearchOf(NumberFilters.UnderReviewOf(team.TeamId))),
        new(NumberKind.Projects, localizer["NumberActiveProjects"], team.ActiveProjectCount, SearchOf(NumberFilters.ActiveProjectsOf(team.TeamId))),
    ];

    private static string SearchOf(FilterGroup filter) => SearchAddress.Write(new SearchQuery(string.Empty, filter));
}
