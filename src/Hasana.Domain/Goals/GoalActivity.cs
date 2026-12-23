using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Activity;
using Hasana.Domain.Names;
using Hasana.Domain.People;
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

    public Goal Goal { get; set; } = null!;

    public Person? Actor { get; set; }

    public Person? FromOwner { get; set; }

    public Person? ToOwner { get; set; }

    /// <summary>The descriptions before and after, when the entry is a description change.</summary>
    public GoalDescriptionRevision? Revision { get; set; }

    /// <remarks>Only a person changes a description, so an entry that holds one has its actor.</remarks>
    long IDescriptionEntry.ActorId => ActorId!.Value;

    bool IDescriptionEntry.IsByAgent => false;

    IDescriptionRevision? IDescriptionEntry.DescriptionRevision => Revision;
}
