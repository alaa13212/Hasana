using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What the asking side of a task sets to add or change an Expected deliverable.</summary>
public sealed class ExpectedDeliverableForm : ExpectedDeliverableFormBase
{
    public long TaskId { get; set; }

    /// <summary>The id of the Expected deliverable changed; null for a new one.</summary>
    public long? Id { get; set; }

    /// <summary>What the Expected deliverable changed held as the person read it; null for a new one.</summary>
    public ExpectedDeliverableValues? Before { get; set; }

    /// <summary>The form that changes <paramref name="expected" /> of the task with <paramref name="taskId" />.</summary>
    public static ExpectedDeliverableForm From(ExpectedDeliverableView expected, long taskId)
    {
        ExpectedDeliverableForm form = new() { TaskId = taskId, Id = expected.Id, Before = expected.Values };
        form.Fill(expected.Values);
        return form;
    }

    /// <summary>Goes on from <paramref name="latest" />, which somebody else made of what the form changes: each answer the person left as it was becomes theirs.</summary>
    public void Take(ExpectedDeliverableValues latest)
    {
        ExpectedDeliverableValues typed = ToValues();
        if (typed.KindId == Before?.KindId)
            KindId = latest.KindId;

        if (typed.Name == Before?.Name)
            Name = latest.Name;

        if (typed.Note == Before?.Note)
            Note = latest.Note;

        if (typed.Approver == Before?.Approver)
            Approver = latest.Approver;

        Before = latest;
    }
}
