using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What assigning a task asks: the task and the person to assign.</summary>
public sealed class AssignTaskForm
{
    public long TaskId { get; set; }

    /// <summary>The id of the person; null until one is picked.</summary>
    [Chosen(Refusal.UnknownPerson)]
    public long? PersonId { get; set; }
}
