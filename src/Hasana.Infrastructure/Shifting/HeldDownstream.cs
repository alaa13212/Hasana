namespace Hasana.Infrastructure.Shifting;

/// <summary>The ids of the tasks downstream of a change's roots, every one held by the change.</summary>
internal sealed record HeldDownstream(IReadOnlyList<long> TaskIds)
{
    /// <summary>The most tasks downstream of a change that a shift reaches.</summary>
    public const int MAX_TASKS = 500;

    /// <summary>The most dependencies in a row, from a change's roots, that a shift follows.</summary>
    public const int MAX_DEPTH = 50;
}
