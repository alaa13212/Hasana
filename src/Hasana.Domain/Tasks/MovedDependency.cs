namespace Hasana.Domain.Tasks;

/// <summary>A dependency that merging a duplicate took away or added.</summary>
public sealed class MovedDependency
{
    public long BlockingTaskId { get; set; }

    public long BlockedTaskId { get; set; }

    public DependencyType Type { get; set; }

    /// <summary>What <paramref name="link" /> links, and how.</summary>
    public static MovedDependency From(Dependency link) => new() { BlockingTaskId = link.BlockingTaskId, BlockedTaskId = link.BlockedTaskId, Type = link.Type };
}
