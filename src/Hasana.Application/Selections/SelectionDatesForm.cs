using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;

namespace Hasana.Application.Selections;

/// <summary>A change of the Start date, the Due date or both of every task of a Selection.</summary>
public sealed class SelectionDatesForm : ISelectionForm
{
    public List<long> TaskIds { get; set; } = [];

    /// <summary>The Due date every task gets; left out, each keeps its own.</summary>
    public DateUpdate? Due { get; set; }

    /// <summary>The Start date every task gets; left out, each keeps its own unless the Due date takes it along.</summary>
    public DateUpdate? Start { get; set; }

    /// <summary>An optional preset reason from Organisation settings, or Other, for the changes of Due dates.</summary>
    public string? ReasonPreset { get; set; }

    /// <summary>Optional free-text explanation for the changes of Due dates.</summary>
    [MaxTextLength(Refusal.DueDateReasonTooLong, ChangeDatesForm.MAX_REASON_TEXT_LENGTH)]
    public string ReasonText { get; set; } = string.Empty;

    /// <summary>Whether the people concerned are told only once <see cref="ITaskDateService.CloseDateChangeAsync" /> is called or the Undo token expires.</summary>
    public bool IsNoticeHeld { get; set; }

    /// <summary>An agent's <paramref name="change" /> of several tasks, whose notices go out at once.</summary>
    public static SelectionDatesForm From(AgentDatesChange change) =>
        new() { TaskIds = [.. change.TaskIds ?? []], Due = change.Due, Start = change.Start, ReasonPreset = change.ReasonPreset, ReasonText = change.ReasonText };
}
