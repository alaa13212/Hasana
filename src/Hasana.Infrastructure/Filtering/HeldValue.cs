namespace Hasana.Infrastructure.Filtering;

/// <summary>One value a task has in a field; null for a task without one.</summary>
internal sealed class HeldValue<TValue>
{
    public required long TaskId { get; init; }

    public required TValue Value { get; init; }
}
