using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What the asking side of a task sets to add or change an Expected deliverable.</summary>
public sealed class ExpectedDeliverableForm
{
    public long TaskId { get; set; }

    /// <summary>The id of the Expected deliverable changed; null for a new one.</summary>
    public long? Id { get; set; }

    /// <summary>What the Expected deliverable changed held as the person read it; null for a new one.</summary>
    public ExpectedDeliverableValues? Before { get; set; }

    /// <summary>The kind expected, among those a review request offers on the task or the one it has; null for none.</summary>
    public long? KindId { get; set; }

    /// <summary>Its name; empty only with a kind, whose name it then goes by.</summary>
    [NotBlank(Refusal.MissingExpectedDeliverableName, When = nameof(HasNoKind))]
    [MaxTextLength(Refusal.DeliverableNameTooLong, ExpectedDeliverable.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    [MaxTextLength(Refusal.ExpectedDeliverableNoteTooLong, ExpectedDeliverable.MAX_NOTE_LENGTH)]
    public string Note { get; set; } = string.Empty;

    /// <summary>Who is to approve it; null for nobody.</summary>
    public ExpectedApprover? Approver { get; set; }

    /// <summary>Whether no kind is picked.</summary>
    public bool HasNoKind => KindId is null;

    /// <summary>The form that changes <paramref name="expected" /> of the task with <paramref name="taskId" />.</summary>
    public static ExpectedDeliverableForm From(ExpectedDeliverableView expected, long taskId) => new()
    {
        TaskId = taskId,
        Id = expected.Id,
        Before = expected.Values,
        KindId = expected.Kind?.Id,
        Name = expected.Name,
        Note = expected.Note,
        Approver = expected.Approver?.Who,
    };

    /// <summary>What the form sets.</summary>
    public ExpectedDeliverableValues ToValues() => new(KindId, Name.Trim(), Note.Trim(), Approver);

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
