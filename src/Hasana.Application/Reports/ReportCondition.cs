using System.Text.Json;
using System.Text.Json.Serialization;
using Hasana.Application.Extensions;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Domain.Reports;

namespace Hasana.Application.Reports;

/// <summary>A number of a Report, whose tasks a search lists: whose Report, over which days, and which row, reviewer and number of it.</summary>
public sealed record ReportCondition
{
    /// <summary>The longest text that writes one.</summary>
    private const int MAX_TEXT_LENGTH = 4000;

    private static readonly JsonSerializerOptions OPTIONS = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        IgnoreReadOnlyProperties = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>What the Report is on; null for a person's own.</summary>
    public ReportSubject? Subject { get; init; }

    /// <summary>The id of the person whose own Report it is; null for one on a team, project or portfolio.</summary>
    public long? PersonId { get; init; }

    /// <summary>The first and the last day the number counted.</summary>
    public ReportDates? Dates { get; init; }

    public ReportNumber Number { get; init; }

    /// <summary>The days of the whole Report, when the number is that of one week or month of its charts; null when it is not.</summary>
    public ReportDates? Within { get; init; }

    /// <summary>How the Report's table is grouped; null for the way it starts.</summary>
    public ReportGroupBy? By { get; init; }

    /// <summary>The row of that table; null for a number of the whole Report.</summary>
    public ReportRowKey? Row { get; init; }

    /// <summary>Whether it counts the reviews a team gives, and not those on the Report's own work.</summary>
    public bool IsGiven { get; init; }

    /// <summary>The reviewer whose row the number stands in, without their name; null for everyone.</summary>
    public Reviewer? Reviewer { get; init; }

    /// <summary>Whether it can name a number of a Report.</summary>
    [JsonIgnore]
    public bool IsValid => Dates is not null && Enum.IsDefined(Number) && IsOnOne && IsRowValid && IsReviewerValid && Write().Length <= MAX_TEXT_LENGTH;

    private bool IsOnOne => Subject is { } subject ? PersonId is null && Enum.IsDefined(subject.Kind) : PersonId is not null;

    private bool IsRowValid => By is { } by ? by.IsValid && (Row is null || (Enum.IsDefined(Row.Kind) && Row.TypeAndKind is null or { TypeName: not null, KindName: not null })) : Row is null;

    private bool IsReviewerValid => (!IsGiven && Reviewer is null)
                                    || (Number.IsOfReviews && Row is null && Subject is { } subject && (!IsGiven || subject.Kind == ReportSubjectKind.Team)
                                        && (Reviewer is not { } reviewer || Enum.IsDefined(reviewer.Kind)));

    /// <summary>The number <paramref name="text" /> names; null for no text, and one that is not <see cref="IsValid" /> for text that names none.</summary>
    public static ReportCondition? Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        try
        {
            return JsonSerializer.Deserialize<ReportCondition>(text, OPTIONS) ?? new ReportCondition();
        }
        catch (JsonException)
        {
            return new ReportCondition();
        }
    }

    /// <summary>Refuses <paramref name="condition" /> with <see cref="Refusal.ReportNumberNotShown" /> unless it is null or <see cref="IsValid" />.</summary>
    public static void Enforce(ReportCondition? condition)
    {
        if (condition is { IsValid: false })
            throw new RefusedException(Refusal.ReportNumberNotShown);
    }

    /// <summary>Whether it is a number of the own Report of someone other than the person with <paramref name="readerId" />, null for an unknown reader.</summary>
    public bool IsOfAnother(long? readerId) => PersonId is { } personId && personId != readerId;

    /// <summary>The number as an address writes it.</summary>
    public string Write() => JsonSerializer.Serialize(this, OPTIONS);

    /// <summary>The ids of the things of <paramref name="type" /> it names.</summary>
    public IEnumerable<long> NamedIds(FilterValueType type)
    {
        long?[] ids = type switch
        {
            FilterValueType.Team => [Subject?.TeamId, IdOfRow(ReportGrouping.Team), IdOfReviewer(ReviewerKind.UnroutedTeam)],
            FilterValueType.Project => [Subject?.ProjectId, IdOfRow(ReportGrouping.Project)],
            FilterValueType.Portfolio => [Subject?.PortfolioId],
            FilterValueType.Tag => [IdOfRow(ReportGrouping.Tag)],
            FilterValueType.Person => [IdOfReviewer(ReviewerKind.Person)],
            _ => [],
        };
        return ids.OfType<long>();
    }

    private long? IdOfRow(ReportGrouping grouping) => By?.Grouping == grouping ? Row?.Id : null;

    private long? IdOfReviewer(ReviewerKind kind) => Reviewer is { } reviewer && reviewer.Kind == kind ? reviewer.Id : null;
}
