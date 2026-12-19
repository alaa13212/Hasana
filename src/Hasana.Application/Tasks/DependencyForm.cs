using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What adding or retyping a dependency asks: the task, the other task, which side of the dependency the other is on and its type.</summary>
public sealed class DependencyForm
{
    public long TaskId { get; set; }

    /// <summary>The id of the other task; null until one is picked.</summary>
    [Chosen(Refusal.UnknownTask)]
    public long? OtherTaskId { get; set; }

    public DependencyDirection Direction { get; set; }

    public DependencyType Type { get; set; }
}
