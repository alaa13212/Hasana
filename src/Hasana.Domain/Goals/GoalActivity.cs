using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Activity;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Goals;

/// <summary>One entry in a goal's activity: who made or changed what, from what, to what and when.</summary>
[Index(nameof(GoalId), nameof(At))]
public sealed class GoalActivity : IDescriptionEntry
{
    public long Id { get; set; }

    public long GoalId { get; set; }

    /// <summary>The id of the person who made the change; null for one Hasana made.</summary>
    public long? ActorId { get; set; }

    public ActorKind ActorKind { get; set; }

    public DateTimeOffset At { get; set; }

    public GoalActivityKind Kind { get; set; }

    /// <summary>The name before, for a <see cref="GoalActivityKind.NameChanged" /> entry.</summary>
    [StringLength(DisplayName.MAX_LENGTH)] public string? FromName { get; set; }

    /// <summary>The name after, for a <see cref="GoalActivityKind.NameChanged" /> entry.</summary>
    [StringLength(DisplayName.MAX_LENGTH)] public string? ToName { get; set; }

    /// <summary>The Goal owner before, for a <see cref="GoalActivityKind.OwnerChanged" /> entry; null for none.</summary>
    public long? FromOwnerId { get; set; }

    /// <summary>The Goal owner after, for a <see cref="GoalActivityKind.OwnerChanged" /> entry; null for none.</summary>
    public long? ToOwnerId { get; set; }

    /// <summary>The Goal period before, for a <see cref="GoalActivityKind.PeriodChanged" /> entry.</summary>
    public GoalPeriod? FromPeriod { get; set; }

    /// <summary>The Goal period after, for a <see cref="GoalActivityKind.PeriodChanged" /> entry.</summary>
    public GoalPeriod? ToPeriod { get; set; }

    /// <summary>The Status cadence before, for a <see cref="GoalActivityKind.StatusCadenceChanged" /> entry.</summary>
    public StatusCadence? FromCadence { get; set; }

    /// <summary>The Status cadence after, for a <see cref="GoalActivityKind.StatusCadenceChanged" /> entry.</summary>
    public StatusCadence? ToCadence { get; set; }

    /// <summary>What was connected, disconnected or reweighted, for an entry about a connected item; null for any other.</summary>
    public GoalItemKind? ItemKind { get; set; }

    /// <summary>The id of the sub-goal the entry is about; null for none, and once it is gone for good.</summary>
    public long? SubgoalId { get; set; }

    /// <summary>The id of the project the entry is about; null for none, and once it is gone for good.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The id of the portfolio the entry is about; null for none, and once it is gone for good.</summary>
    public long? PortfolioId { get; set; }

    /// <summary>The weight before, for a <see cref="GoalActivityKind.ItemReweighted" /> entry.</summary>
    public int? FromWeight { get; set; }

    /// <summary>The weight after, for a <see cref="GoalActivityKind.ItemReweighted" /> entry.</summary>
    public int? ToWeight { get; set; }

    /// <summary>The measure before, for a <see cref="GoalActivityKind.MeasureChanged" /> entry.</summary>
    public GoalMeasure? FromMeasure { get; set; }

    /// <summary>The measure after, for a <see cref="GoalActivityKind.MeasureChanged" /> entry.</summary>
    public GoalMeasure? ToMeasure { get; set; }

    /// <summary>The visibility before, for a <see cref="GoalActivityKind.VisibilityChanged" /> entry.</summary>
    public ItemVisibility? FromVisibility { get; set; }

    /// <summary>The visibility after, for a <see cref="GoalActivityKind.VisibilityChanged" /> entry.</summary>
    public ItemVisibility? ToVisibility { get; set; }

    /// <summary>What the Status update said, for an entry about one, or the result, for a <see cref="GoalActivityKind.Closed" /> entry; null for any other.</summary>
    public GoalStatus? Status { get; set; }

    /// <summary>The title of the Status update the entry is about, empty for one without; null for an entry about none.</summary>
    [StringLength(DisplayName.MAX_LENGTH)] public string? StatusUpdateTitle { get; set; }

    public Goal Goal { get; set; } = null!;

    public Person? Actor { get; set; }

    public Person? FromOwner { get; set; }

    public Person? ToOwner { get; set; }

    public Goal? Subgoal { get; set; }

    public Project? Project { get; set; }

    public Portfolio? Portfolio { get; set; }

    /// <summary>The descriptions before and after, when the entry is a description change.</summary>
    public GoalDescriptionRevision? Revision { get; set; }

    IDescriptionRevision? IDescriptionEntry.DescriptionRevision => Revision;

    /// <summary>An entry of <paramref name="kind" /> about the item of <paramref name="connection" />, for the goal it is connected to.</summary>
    public static GoalActivity About(GoalConnection connection, GoalActivityKind kind) => new()
    {
        GoalId = connection.GoalId,
        Kind = kind,
        ItemKind = connection.Item.Kind,
        SubgoalId = connection.SubgoalId,
        ProjectId = connection.ProjectId,
        PortfolioId = connection.PortfolioId,
    };
}
