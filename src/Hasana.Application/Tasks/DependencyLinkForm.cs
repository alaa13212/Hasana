using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>Names a dependency of a task: the task, the other task and which side of the dependency the other is on.</summary>
public class DependencyLinkForm
{
    public long TaskId { get; set; }

    /// <summary>The id of the other task; null until one is picked.</summary>
    [Chosen(Refusal.MissingTask, Refusal.UnknownTask)]
    public long? OtherTaskId { get; set; }

    public DependencyDirection Direction { get; set; }
}
