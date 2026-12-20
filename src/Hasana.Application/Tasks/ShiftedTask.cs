using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A dependent task a shift moved, with its dates before and after.</summary>
/// <param name="Name">The task's name; null for one the caller may not read, shown as Private task.</param>
public sealed record ShiftedTask(long TaskId, string? Name, DateMove Due, DateMove Start);
