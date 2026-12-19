namespace Hasana.Application.Tasks;

/// <summary>What removing a dependency asks: the task, the other task and which side of the dependency the other is on.</summary>
public sealed class RemoveDependencyForm
{
    public long TaskId { get; set; }

    public long OtherTaskId { get; set; }

    public DependencyDirection Direction { get; set; }
}
