using Hasana.Application.Tasks;

namespace Hasana.Application.Selections;

/// <summary>A tag of any project of the selected tasks.</summary>
/// <param name="Tag">The tag.</param> <param name="TaggedCount">How many of the tasks have it.</param>
/// <param name="BlockingAdd">The tasks without the tag that cannot take it.</param> <param name="BlockingRemove">The tasks with the tag that it cannot be taken off.</param>
public sealed record SelectionTag(TagSummary Tag, int TaggedCount, IReadOnlyList<BlockingTask> BlockingAdd, IReadOnlyList<BlockingTask> BlockingRemove)
{
    /// <summary><paramref name="tag" /> as it stands on the selected tasks.</summary>
    public static SelectionTag From(TagSummary tag, SelectionTagReadout readout) => new(tag, readout.TaggedCount, readout.BlockingAdd, readout.BlockingRemove);
}
