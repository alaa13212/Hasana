using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>A task's span before and after a move; null for a side without a Due date.</summary>
internal readonly record struct SpanMove(TaskSpan? Before, TaskSpan? After)
{
    /// <summary>Whether the move can pull a dependent: the task gained a span, or its Start date or Due date moved later.</summary>
    public bool IsLater => After is { } after && (Before is not { } before || after.Due > before.Due || after.Start > before.Start);
}
