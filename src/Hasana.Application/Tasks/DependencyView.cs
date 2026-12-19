using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A dependency seen from one of its tasks, which the reader may retype and remove when <c>CanChange</c>; <c>TaskId</c> and <c>Name</c> are null when the reader may not read the other task, which shows only whether it is still open.</summary>
public sealed record DependencyView(long? TaskId, string? Name, DependencyType Type, bool IsOpen, bool CanChange);
