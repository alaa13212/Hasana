using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A dependency seen from one of its tasks, which the reader may retype and remove when <c>CanChange</c>; <c>TaskId</c> and <c>Name</c> are null when the reader may not read the other task, which shows only whether it is still open.</summary>
public sealed record DependencyView(long? TaskId, string? Name, DependencyType Type, bool IsOpen, bool CanChange)
{
    /// <summary>The view of <paramref name="entry" />, naming the other task only when the caller may read it.</summary>
    public static DependencyView From(DependencyEntry entry) =>
        new(entry.IsReadable ? entry.TaskId : null, entry.IsReadable ? entry.Name : null, entry.Type, entry.IsOpen, entry.CanChange);
}
