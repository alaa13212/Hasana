using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What changing a task's description asks: the task, the new description and the one it replaces.</summary>
public sealed class TaskDescriptionForm : DescriptionFormBase
{
    public long TaskId { get; set; }
}
