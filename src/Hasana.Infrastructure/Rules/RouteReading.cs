using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Rules;

/// <summary>The task a route is looked for, and with whose rights.</summary>
/// <param name="OfRule">What the Rule may read.</param>
internal readonly record struct RouteReading(long TaskId, ReadScope OfRule)
{
    /// <summary>What the person who tries the Rule may read: nothing beyond it counts, and what it leaves out is gone to them. Null for a run.</summary>
    public ReadScope? TriedBy { get; init; }
}
