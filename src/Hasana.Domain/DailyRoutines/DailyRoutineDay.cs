using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.People;

namespace Hasana.Domain.DailyRoutines;

/// <summary>How the last day of a person's Daily routine stands; the next day replaces it, and nobody else sees it.</summary>
public sealed class DailyRoutineDay
{
    [Key]
    public long PersonId { get; set; }

    /// <summary>The Working day it tells of, in the organisation's time zone.</summary>
    public DateOnly Day { get; set; }

    public DailyRoutineOutcome Outcome { get; set; }

    /// <summary>Whether a screen told the person that every step is done.</summary>
    public bool IsDoneSaid { get; set; }

    /// <summary>Whether the day's reminder was handed to the person's Notice channels.</summary>
    public bool IsReminded { get; set; }

    [ForeignKey(nameof(PersonId))] public Person Person { get; set; } = null!;

    /// <summary>How a day that stood at <paramref name="before" />, null for one not begun, stands with something left to do or nothing.</summary>
    public static DailyRoutineOutcome Decide(DailyRoutineOutcome? before, bool isAnythingLeft) => before switch
    {
        null => isAnythingLeft ? DailyRoutineOutcome.Open : DailyRoutineOutcome.NothingLeft,
        DailyRoutineOutcome.Open when !isAnythingLeft => DailyRoutineOutcome.Finished,
        { } standing => standing,
    };
}
