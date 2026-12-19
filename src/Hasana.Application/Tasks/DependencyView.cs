using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A dependency seen from one of its tasks; <c>TaskId</c> and <c>Name</c> are null when the reader may not read the other task, which shows only whether it is still open.</summary>
public sealed record DependencyView(long? TaskId, string? Name, DependencyType Type, bool IsOpen, bool CanRemove)
{
    /// <summary>Whether the other task is one the reader may not read.</summary>
    public bool IsPrivate => TaskId is null;
}
