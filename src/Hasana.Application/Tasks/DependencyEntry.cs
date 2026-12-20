using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>The task at the other end of a dependency, whether it blocks the task asked about, whether it is open, whether the caller may read it, the team of its project, whether the caller holds it and whether the caller may change the dependency.</summary>
public sealed record DependencyEntry(bool IsBlocking, long TaskId, string Name, DependencyType Type, bool IsOpen, bool IsReadable, long TeamId, bool IsHeld)
{
    public bool CanChange { get; init; }
}
