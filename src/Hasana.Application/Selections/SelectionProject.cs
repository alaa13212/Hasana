namespace Hasana.Application.Selections;

/// <summary>A project that lists some of the selected tasks.</summary>
/// <param name="BlockingMove">The tasks that cannot be moved within it.</param> <param name="BlockingRemove">The tasks that cannot be taken out of it.</param>
public sealed record SelectionProject(long ProjectId, IReadOnlyList<BlockingTask> BlockingMove, IReadOnlyList<BlockingTask> BlockingRemove);
