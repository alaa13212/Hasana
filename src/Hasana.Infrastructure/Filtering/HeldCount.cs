namespace Hasana.Infrastructure.Filtering;

/// <summary>How many tasks have one value, or are shown whatever the value.</summary>
internal sealed class HeldCount<TValue>
{
    public required TValue Value { get; init; }

    /// <summary>Whether the tasks are shown whatever the value.</summary>
    public required bool IsAlways { get; init; }

    public required int Count { get; init; }
}
