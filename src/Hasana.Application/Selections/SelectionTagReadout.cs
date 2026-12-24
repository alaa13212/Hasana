namespace Hasana.Application.Selections;

/// <summary>What is read beside a tag for a <see cref="SelectionTag" />: how many of the tasks have it, and those that cannot take it or have it taken off.</summary>
public readonly record struct SelectionTagReadout(int TaggedCount, IReadOnlyList<BlockingTask> BlockingAdd, IReadOnlyList<BlockingTask> BlockingRemove);
