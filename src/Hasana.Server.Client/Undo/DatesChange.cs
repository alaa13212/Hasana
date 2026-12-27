using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Undo;

/// <summary>A change of the dates of the task named <paramref name="TaskName" />, which <paramref name="Form" /> asks for.</summary>
/// <param name="Before">The dates the task has.</param>
/// <param name="IsMilestone">Whether the task is a Milestone.</param>
public sealed record DatesChange(string TaskName, ChangeDatesForm Form, DateRange Before, bool IsMilestone)
{
    /// <summary>What the server is expected to answer, but for what it shifts; null when the task has those dates already.</summary>
    public DateChangeResult? Expected
    {
        get
        {
            DateChangeResult expected = DateChangeResult.Expected(MoveOf(Before.Start, Form.Start), MoveOf(Before.End, Form.Due)).Marked(IsMilestone);
            return expected.Due.IsMoved || expected.Start.IsMoved ? expected : null;
        }
    }

    /// <summary>The change that <paramref name="form" /> asks of <paramref name="task" />.</summary>
    public static DatesChange Of(TaskRow task, ChangeDatesForm form) => new(task.Name, form, new DateRange(task.StartDate, task.DueDate), task.IsMilestone);

    private static DateMove MoveOf(DateOnly? before, DateUpdate? update) => update is null ? default : new DateMove(before, update.Date);
}
