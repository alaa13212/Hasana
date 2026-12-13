namespace Hasana.Application.Reviews;

/// <summary>What asking for approval again asks: the task and which of its deliverables.</summary>
public sealed class ResubmitForm
{
    public long TaskId { get; set; }

    public long DeliverableId { get; set; }
}
