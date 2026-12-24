using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Goals;

/// <summary>A value someone set for a goal by hand, a point of its progress line.</summary>
[Index(nameof(GoalId), nameof(At))]
public sealed class GoalValue
{
    public long Id { get; set; }

    public long GoalId { get; set; }

    /// <summary>The number of the line the value is on, as <see cref="Goal.Line" /> was when it was set.</summary>
    public int Line { get; set; }

    /// <summary>The way the goal was measured when the value was set.</summary>
    public GoalMeasureKind Kind { get; set; }

    /// <summary>The unit the value was set in; empty for a percentage.</summary>
    [StringLength(GoalMeasure.MAX_UNIT_LENGTH)] public string Unit { get; set; } = string.Empty;

    public decimal Number { get; set; }

    /// <summary>The id of the person who set the value.</summary>
    public long PersonId { get; set; }

    public DateTimeOffset At { get; set; }

    /// <summary>The number with what it counts.</summary>
    public GoalAmount Amount => new(Kind, Unit, Number);

    public Goal Goal { get; set; } = null!;

    [DeleteBehavior(DeleteBehavior.Restrict)] public Person Person { get; set; } = null!;
}
