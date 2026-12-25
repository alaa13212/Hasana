using Hasana.Application.Filtering;
using Hasana.Application.Reports;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words for the rows and numbers of a Report and for the tasks and reviews behind them.</summary>
public static class ReportNumberText
{
    /// <summary>What a table grouped by <paramref name="by" /> has rows of: the field's own name, or such as "Team".</summary>
    public static string GroupingName(this IStringLocalizer<Strings> localizer, ReportGroupBy by) => localizer.WordOr(by.FieldName, $"ReportGrouping{by.Grouping}");

    /// <summary>The name of <paramref name="row" /> in a table by <paramref name="grouping" />.</summary>
    public static string RowName(this IStringLocalizer<Strings> localizer, ReportGrouping grouping, (ReportRowKey Key, string? Name) row) => row.Key switch
    {
        { Kind: ReportRowKind.None } => localizer[$"ReportNone{grouping}"],
        { Kind: ReportRowKind.Private } => localizer[grouping == ReportGrouping.Project ? "ReportPrivateProjects" : "SearchPrivate"],
        { TypeAndKind: { } typeAndKind } => localizer.TypeAndKindName(typeAndKind),
        _ => row.Name ?? row.Key.Option ?? localizer["SearchPrivate"],
    };

    /// <summary>Whom a review waited on.</summary>
    public static string ReviewerName(this IStringLocalizer<Strings> localizer, Reviewer reviewer) => reviewer.Kind switch
    {
        ReviewerKind.Person => reviewer.Name!.Isolated(),
        ReviewerKind.UnroutedTeam => localizer["ReviewersUnrouted", reviewer.Name!.Isolated()],
        _ => localizer.Name(reviewer.Kind),
    };

    /// <summary>Which number of which Report <paramref name="condition" /> names, by what <paramref name="naming" /> calls things.</summary>
    public static ReportNumberWords ReportNumber(this IStringLocalizer<Strings> localizer, ReportCondition condition, ReportNaming naming)
    {
        if (!condition.IsValid)
            return new ReportNumberWords(string.Empty, localizer["ReportNumberUnknown"]);

        Func<FilterValueType, long, string> nameOf = naming.NameOf;

        string number = localizer[condition.IsGiven ? $"ReportGivenNumber{condition.Number}" : $"ReportNumber{condition.Number}"];
        if (condition is { By: { } by, Row: { } row })
            number = localizer["ReportNumberOf", number.Isolated(), localizer.RowName(by.Grouping, (row, NameOfRow())).Isolated()];
        else if (condition.Reviewer is { } reviewer)
            number = localizer["ReportNumberOf", number.Isolated(), localizer.ReviewerName(reviewer with { Name = NameOfReviewer(reviewer) }).Isolated()];

        string source = NameOfSubject() is { } subject ? localizer["ReportNumberFrom", subject.Isolated()] : localizer[condition.IsOfAnother(naming.ReaderId) ? "ReportNumberFromAnother" : "ReportNumberFromMine"];
        return new ReportNumberWords(source, number);

        string? NameOfSubject() => condition.Subject is not { } on ? null
            : on.TeamId is { } teamId ? nameOf(FilterValueType.Team, teamId)
            : on.ProjectId is { } projectId ? nameOf(FilterValueType.Project, projectId)
            : nameOf(FilterValueType.Portfolio, on.Id);

        string? NameOfRow() => row.Id is not { } id ? null : by.Grouping switch
        {
            ReportGrouping.Team => nameOf(FilterValueType.Team, id),
            ReportGrouping.Project => nameOf(FilterValueType.Project, id),
            _ => nameOf(FilterValueType.Tag, id),
        };

        string? NameOfReviewer(Reviewer asked) =>
            asked.Id is not { } id ? null : nameOf(asked.Kind == ReviewerKind.UnroutedTeam ? FilterValueType.Team : FilterValueType.Person, id);
    }

    /// <summary>How long <paramref name="review" /> took or has waited and how late it is, such as "answered in 2 days, 1 working day late".</summary>
    public static string AnswerTime(this IStringLocalizer<Strings> localizer, ReportedReview review)
    {
        string kind = review.IsAnswered ? "Answered" : review.IsWaiting ? "Waiting" : "Ended";
        string time = localizer[$"ReportedReview{kind}", localizer.DurationInPhrase(review.Time.ToShownHours()).Isolated()];
        return review.DaysLate == 0 ? time : localizer["ReportedReviewLate", time.Isolated(), localizer.WorkingDays(review.DaysLate)];
    }

    private static string TypeAndKindName(this IStringLocalizer<Strings> localizer, ReviewTypeAndKind typeAndKind)
    {
        string type = localizer.WordOr(typeAndKind.TypeName, $"ReportUntyped{typeAndKind.Kind}");
        string? kind = typeAndKind.Carries is { } carries ? localizer.KindName(carries, typeAndKind.KindName) : null;
        return kind is null ? type : localizer["ReportTypeWithKind", type.Isolated(), kind.Isolated()];
    }
}
