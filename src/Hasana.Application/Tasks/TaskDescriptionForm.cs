using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What changing a task's description asks: the task, the new description and whether its writer is done with it.</summary>
public sealed class TaskDescriptionForm : MentioningDescriptionFormBase
{
    public long TaskId { get; set; }
}
