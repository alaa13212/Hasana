using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What somebody asks of an Expected deliverable, on a task or in a template.</summary>
public abstract class ExpectedDeliverableFormBase
{
    /// <summary>The kind expected, among those on offer or the one it has; null for none.</summary>
    public long? KindId { get; set; }

    /// <summary>Its name; empty only with a kind, whose name it then goes by.</summary>
    [NotBlank(Refusal.MissingExpectedDeliverableName, When = nameof(IsNameNeeded))]
    [MaxTextLength(Refusal.DeliverableNameTooLong, ExpectedDeliverableBase.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    [MaxTextLength(Refusal.ExpectedDeliverableNoteTooLong, ExpectedDeliverableBase.MAX_NOTE_LENGTH)]
    public string Note { get; set; } = string.Empty;

    /// <summary>Who is to approve it; null for nobody.</summary>
    public ExpectedApprover? Approver { get; set; }

    /// <summary>Whether no kind is picked.</summary>
    public bool HasNoKind => KindId is null;

    /// <summary>Whether it cannot go without a name.</summary>
    public virtual bool IsNameNeeded => HasNoKind;

    /// <summary>What the form sets.</summary>
    public ExpectedDeliverableValues ToValues() => new(KindId, Name.Trim(), Note.Trim(), Approver);

    /// <summary>Answers with <paramref name="values" />.</summary>
    protected void Fill(ExpectedDeliverableValues values) => (KindId, Name, Note, Approver) = (values.KindId, values.Name, values.Note, values.Approver);
}
