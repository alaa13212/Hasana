using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Goals;

/// <summary>A value of a goal, a point of its progress line: one someone set by hand, the one kept each day for an automatic goal, or the one an import brought.</summary>
[Index(nameof(GoalId), nameof(At))]
[Index(nameof(GoalId), nameof(Line), nameof(Day), IsUnique = true)]
public sealed class GoalValue
{
    public long Id { get; set; }

    public long GoalId { get; set; }

    /// <summary>The number of the line the value is on, as <see cref="Goal.Line" /> was then.</summary>
    public int Line { get; set; }

    /// <summary>The way the goal was measured then.</summary>
    public GoalMeasureKind Kind { get; set; }

    /// <summary>The unit the value counts; empty for a percentage.</summary>
    [StringLength(GoalMeasure.MAX_UNIT_LENGTH)] public string Unit { get; set; } = string.Empty;

    public decimal Number { get; set; }

    /// <summary>The id of the person who set the value; null for one kept by the day or imported.</summary>
    public long? PersonId { get; set; }

    /// <summary>The organisation's day the value is kept for; null for any other.</summary>
    public DateOnly? Day { get; set; }

    public DateTimeOffset At { get; set; }

    /// <summary>The number with what it counts.</summary>
    public GoalAmount Amount => new(Kind, Unit, Number);

    public Goal Goal { get; set; } = null!;

    [DeleteBehavior(DeleteBehavior.Restrict)] public Person? Person { get; set; }
}
