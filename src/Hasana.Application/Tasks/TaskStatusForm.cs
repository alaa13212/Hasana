using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What setting a task's status asks: the task and the status.</summary>
public sealed class TaskStatusForm
{
    public long TaskId { get; set; }

    [DefinedValue(Refusal.UnknownStatus)]
    public WorkStatus Status { get; set; }

    /// <summary>Whether the notices of a change that offers Undo wait until the person closes the offer.</summary>
    public bool IsNoticeHeld { get; set; }
}
