using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Sections;

/// <summary>
///     The Section progress of a named section, whatever a filter hides: every task it lists, and those in each part. A Backlog's <c>Completed</c> holds only what
///     it completed within its completion window of <c>WindowDays</c>, null in a Delivery project.
/// </summary>
public sealed record SectionProgress(long Id, string Name, int TaskCount, int Completed, int InReview, int AwaitingDecision, int Late, int OtherOpen, int? WindowDays)
{
    /// <summary>How many tasks are open.</summary>
    public int Open => InReview + AwaitingDecision + Late + OtherOpen;

    /// <summary>How many tasks the parts hold together.</summary>
    public int PartsCount => Completed + Open;

    /// <summary>Whether every task of a Delivery project's section is completed.</summary>
    public bool IsFinished => WindowDays is null && TaskCount > 0 && Open == 0;

    /// <summary>The progress of each of <paramref name="sections" />, in their order, counted by <paramref name="counted" />.</summary>
    public static IReadOnlyList<SectionProgress> ListOf(IEnumerable<SectionHeading> sections, SectionTallies counted)
    {
        ILookup<long?, SectionTally> bySection = counted.Tallies.ToLookup(tally => tally.SectionId);
        return sections.Select(section => From(section, new SectionTallies(bySection[section.Id].ToList(), counted.WindowDays))).ToList();
    }

    /// <summary>How many tasks are in <paramref name="part" />.</summary>
    public int CountOf(SectionPart part) => part switch
    {
        SectionPart.Completed => Completed,
        SectionPart.InReview => InReview,
        SectionPart.AwaitingDecision => AwaitingDecision,
        SectionPart.Late => Late,
        _ => OtherOpen,
    };

    /// <summary>The filter that lists the whole section.</summary>
    public FilterGroup Filter() => FilterWith();

    /// <summary>The filter that, under <see cref="ShowOf" />, lists the tasks in <paramref name="part" />.</summary>
    public FilterGroup FilterOf(SectionPart part) => part switch
    {
        SectionPart.Completed when WindowDays is not null => FilterWith(),
        SectionPart.Completed => FilterWith(new FilterCondition { Field = FilterField.CompletedOn, Operator = FilterOperator.IsNotEmpty }),
        SectionPart.InReview => FilterWith(StatusIs(FilterOperator.Is, OverviewCounts.ReviewStatuses), IsLate(false)),
        SectionPart.AwaitingDecision => FilterWith(StatusIs(FilterOperator.Is, [WorkStatus.AwaitingDecision]), IsLate(false)),
        SectionPart.Late => FilterWith(IsLate(true)),
        _ => FilterWith(StatusIs(FilterOperator.IsNot, [.. OverviewCounts.ReviewStatuses, WorkStatus.AwaitingDecision]), IsLate(false), new FilterCondition { Field = FilterField.CompletedOn, Operator = FilterOperator.IsEmpty }),
    };

    /// <summary>The completion filter that lists the tasks in <paramref name="part" />: a Backlog's completed ones only within its completion window.</summary>
    public TaskFilter ShowOf(SectionPart part) => part == SectionPart.Completed && WindowDays is not null ? TaskFilter.CompletedOnly : TaskFilter.All;

    private static SectionProgress From(SectionHeading section, SectionTallies counted)
    {
        return new SectionProgress(section.Id, section.Name, counted.Tallies.Sum(tally => tally.Count), CountIn(SectionPart.Completed), CountIn(SectionPart.InReview), CountIn(SectionPart.AwaitingDecision),
            CountIn(SectionPart.Late), CountIn(SectionPart.OtherOpen), counted.WindowDays);

        int CountIn(SectionPart part) => counted.Tallies.Where(tally => tally.Part == part).Sum(tally => tally.Count);
    }

    private static FilterCondition StatusIs(FilterOperator comparison, IReadOnlyList<WorkStatus> statuses) =>
        new() { Field = FilterField.Status, Operator = comparison, Values = statuses.Select(status => status.ToString()).ToList() };

    private static FilterCondition IsLate(bool isLate) => new() { Field = FilterField.Late, Operator = FilterOperator.Is, IsNo = !isLate };

    private FilterGroup FilterWith(params FilterCondition[] conditions) => new()
    {
        Conditions = [new FilterCondition { Field = FilterField.Section, Operator = FilterOperator.Is, Values = [Id.ToString(CultureInfo.InvariantCulture)] }, .. conditions],
    };
}
