using Hasana.Domain.Activity;

namespace Hasana.Infrastructure.Activity;

/// <summary>A change to a task: its kind, what it moved from and to, and the person or subtask it concerns; the last three may be absent.</summary>
internal readonly record struct ActivityChange(ActivityKind Kind, string? From = null, string? To = null, long? TargetId = null);
