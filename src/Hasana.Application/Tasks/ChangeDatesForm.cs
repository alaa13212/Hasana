using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;

namespace Hasana.Application.Tasks;

/// <summary>A change of a task's Start date, Due date or both.</summary>
public sealed class ChangeDatesForm
{
    public const int MAX_REASON_TEXT_LENGTH = TaskActivity.MAX_VALUE_LENGTH;

    public long TaskId { get; set; }

    /// <summary>The new Due date; left out, it stays.</summary>
    public DateUpdate? Due { get; set; }

    /// <summary>The new Start date; left out, it stays unless the Due date takes it along.</summary>
    public DateUpdate? Start { get; set; }

    /// <summary>The dates the caller moves the task from, which it must still have; left out, whatever it has is changed.</summary>
    public SeenDates? Seen { get; set; }

    /// <summary>An optional preset reason from Organisation settings, or Other, for a change of the Due date.</summary>
    public string? ReasonPreset { get; set; }

    /// <summary>Optional free-text explanation for a change of the Due date.</summary>
    [MaxTextLength(Refusal.DueDateReasonTooLong, MAX_REASON_TEXT_LENGTH)]
    public string ReasonText { get; set; } = string.Empty;

    /// <summary>Whether the Requester and leads are told only once <see cref="ITaskDateService.CloseDateChangeAsync" /> is called or the Undo token expires.</summary>
    public bool IsNoticeHeld { get; set; }

    /// <summary>An agent's <paramref name="change" /> of the task with <paramref name="taskId" />, whose notices go out at once.</summary>
    public static ChangeDatesForm From(long taskId, AgentDatesChange change) =>
        new() { TaskId = taskId, Due = change.Due, Start = change.Start, ReasonPreset = change.ReasonPreset, ReasonText = change.ReasonText };

    /// <summary>A change of the Due date alone, cleared by a null <paramref name="date" />.</summary>
    public static ChangeDatesForm ForDueDate(long taskId, DateOnly? date) => new() { TaskId = taskId, Due = new DateUpdate(date) };

    /// <summary>A change of the Start date alone, cleared by a null <paramref name="date" />.</summary>
    public static ChangeDatesForm ForStartDate(long taskId, DateOnly? date) => new() { TaskId = taskId, Start = new DateUpdate(date) };
}
