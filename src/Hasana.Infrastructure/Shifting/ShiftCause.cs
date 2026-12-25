using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>What starts a shift: tasks moved by hand or by a Rule, or dependencies just added or retyped, under one ticket.</summary>
/// <param name="Ticket">The ticket the shifts can be undone under; null when they offer no Undo and tell at once.</param>
/// <param name="Downstream">The tasks downstream of the cause that the change already holds; null when it holds only the tasks it moved or linked.</param>
internal sealed record ShiftCause(DateChangeTicket? Ticket, HeldDownstream? Downstream)
{
    /// <summary>The tasks moved by hand or by a Rule, by id, with their spans before and after the move.</summary>
    public IReadOnlyDictionary<long, SpanMove> Moved { get; init; } = new Dictionary<long, SpanMove>();

    /// <summary>The ids of the tasks the shift leaves where they are though none was moved: those of a Selection that had the dates it was given.</summary>
    public IReadOnlySet<long> Fixed { get; init; } = new HashSet<long>();

    /// <summary>The dependencies just added or retyped, whose blocked tasks move only when they now overlap.</summary>
    public IReadOnlyList<Dependency> Links { get; init; } = [];
}
