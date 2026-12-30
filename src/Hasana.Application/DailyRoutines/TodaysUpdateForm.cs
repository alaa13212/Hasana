using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.DailyRoutines;

namespace Hasana.Application.DailyRoutines;

/// <summary>The text of Today's update, to be saved exactly as typed.</summary>
public sealed class TodaysUpdateForm
{
    /// <summary>The day it was written for.</summary>
    [LeftToService(Refusal.TodaysUpdateClosed)]
    public DateOnly Day { get; set; }

    [NotBlank(Refusal.EmptyTodaysUpdate)]
    [MaxTextLength(Refusal.TodaysUpdateTooLong, TodaysUpdate.MAX_LENGTH)]
    public string Text { get; set; } = string.Empty;
}
