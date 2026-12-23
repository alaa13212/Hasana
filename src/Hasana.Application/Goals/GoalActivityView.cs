using Hasana.Application.People;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>One entry of a goal's activity.</summary>
/// <param name="Actor">Who made the change; null for one Hasana made.</param>
/// <param name="RevisionId">The id to ask <see cref="IGoalService.GetDescriptionChangesAsync" /> by, for a description change.</param>
public sealed record GoalActivityView(PersonSummary? Actor, DateTimeOffset At, GoalActivityKind Kind, long? RevisionId = null)
{
    /// <summary>The name before a name change.</summary>
    public string? FromName { get; init; }

    /// <summary>The name after a name change.</summary>
    public string? ToName { get; init; }

    /// <summary>The owner before an owner change; null for none.</summary>
    public PersonSummary? FromOwner { get; init; }

    /// <summary>The owner after an owner change; null for none.</summary>
    public PersonSummary? ToOwner { get; init; }

    /// <summary>The period before a period change.</summary>
    public GoalPeriod? FromPeriod { get; init; }

    /// <summary>The period after a period change.</summary>
    public GoalPeriod? ToPeriod { get; init; }

    /// <summary>The view of an entry, whose people are loaded.</summary>
    public static GoalActivityView From(GoalActivity entry, long? revisionId) =>
        new(SummaryOf(entry.Actor), entry.At, entry.Kind, revisionId)
        {
            FromName = entry.FromName,
            ToName = entry.ToName,
            FromOwner = SummaryOf(entry.FromOwner),
            ToOwner = SummaryOf(entry.ToOwner),
            FromPeriod = entry.FromPeriod,
            ToPeriod = entry.ToPeriod,
        };

    private static PersonSummary? SummaryOf(Domain.People.Person? person) => person is null ? null : PersonSummary.From(person);
}
