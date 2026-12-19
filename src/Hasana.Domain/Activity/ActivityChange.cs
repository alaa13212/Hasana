using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Activity;

/// <summary>One entry to record in a task's activity history.</summary>
public readonly record struct ActivityChange(ActivityKind Kind, string? From = null, string? To = null, long? TargetId = null, string? Reason = null)
{
    /// <summary>The entry for a Start date that moved by <paramref name="move" />.</summary>
    public static ActivityChange StartDateMoved(DateMove move) => new(ActivityKind.StartDateChanged, move.From.ToIsoDate(), move.To.ToIsoDate());
}
