using Hasana.Application.People;
using Hasana.Domain.Activity;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Goals;

/// <summary>One entry of a goal's activity.</summary>
/// <param name="Actor">Who made the change.</param>
/// <param name="RevisionId">The id to ask <see cref="IGoalService.GetDescriptionChangesAsync" /> by, for a description change.</param>
public sealed record GoalActivityView(ActorSummary Actor, DateTimeOffset At, GoalActivityKind Kind, long? RevisionId = null) : IActivityEntry
{
    public long Id { get; init; }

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

    /// <summary>The Status cadence before a change of it.</summary>
    public StatusCadence? FromCadence { get; init; }

    /// <summary>The Status cadence after a change of it.</summary>
    public StatusCadence? ToCadence { get; init; }

    /// <summary>What was connected, disconnected or reweighted; null for any other change.</summary>
    public GoalItemKind? ItemKind { get; init; }

    /// <summary>The name of what was connected, disconnected or reweighted; null when the reader may not read it or it is gone.</summary>
    public string? ItemName { get; init; }

    /// <summary>The weight before an item was reweighted.</summary>
    public int? FromWeight { get; init; }

    /// <summary>The weight after an item was reweighted.</summary>
    public int? ToWeight { get; init; }

    /// <summary>The measure before a change of it.</summary>
    public GoalMeasure? FromMeasure { get; init; }

    /// <summary>The measure after a change of it.</summary>
    public GoalMeasure? ToMeasure { get; init; }

    /// <summary>Who could read the goal before a visibility change.</summary>
    public ItemVisibility? FromVisibility { get; init; }

    /// <summary>Who may read the goal after a visibility change.</summary>
    public ItemVisibility? ToVisibility { get; init; }

    /// <summary>What a posted or deleted Status update said, or the result a closed goal has; null for any other change.</summary>
    public GoalStatus? Status { get; init; }

    /// <summary>The title of a posted or deleted Status update, empty for one without; null for any other change.</summary>
    public string? StatusUpdateTitle { get; init; }

    /// <summary>The view of an entry, whose people are loaded, with what <paramref name="readout" /> holds.</summary>
    public static GoalActivityView From(GoalActivity entry, GoalActivityReadout readout) =>
        new(ActorSummary.Of(entry.Actor, entry.ActorKind), entry.At, entry.Kind, readout.RevisionId)
        {
            Id = entry.Id,
            FromName = entry.FromName,
            ToName = entry.ToName,
            FromOwner = SummaryOf(entry.FromOwner),
            ToOwner = SummaryOf(entry.ToOwner),
            FromPeriod = entry.FromPeriod,
            ToPeriod = entry.ToPeriod,
            FromCadence = entry.FromCadence,
            ToCadence = entry.ToCadence,
            ItemKind = entry.ItemKind,
            ItemName = readout.ItemName,
            FromWeight = entry.FromWeight,
            ToWeight = entry.ToWeight,
            FromMeasure = entry.FromMeasure,
            ToMeasure = entry.ToMeasure,
            FromVisibility = entry.FromVisibility,
            ToVisibility = entry.ToVisibility,
            Status = entry.Status,
            StatusUpdateTitle = entry.StatusUpdateTitle,
        };

    private static PersonSummary? SummaryOf(Domain.People.Person? person) => person is null ? null : PersonSummary.From(person);
}

/// <summary>What an entry's view adds to it: the id of its description change, and the name of the connected item it is about as the reader may read it.</summary>
public readonly record struct GoalActivityReadout(long? RevisionId, string? ItemName);
