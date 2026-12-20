using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>What starts a shift: tasks moved by hand, with their spans before, or dependencies just added or retyped, under one ticket.</summary>
internal sealed record ShiftCause(DateChangeTicket Ticket)
{
    /// <summary>The tasks moved by hand, by id, with their spans before the move; null for a task that had no Due date.</summary>
    public IReadOnlyDictionary<long, TaskSpan?> Moved { get; init; } = new Dictionary<long, TaskSpan?>();

    /// <summary>The dependencies just added or retyped, whose blocked tasks move only when they now overlap.</summary>
    public IReadOnlyList<Dependency> Links { get; init; } = [];
}
