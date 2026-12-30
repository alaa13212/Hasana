using Hasana.Domain.People;

namespace Hasana.Domain.Reviews;

/// <summary>What a deactivated person can keep from going on: a deliverable or a Decision request.</summary>
public interface IStallable
{
    /// <summary>Whether it cannot go on without a deactivated person until somebody else is asked.</summary>
    bool IsStalled { get; }

    /// <summary>The deactivated person it cannot go on without while it is stalled.</summary>
    long StalledById { get; }

    /// <summary>The id of the current round's Author.</summary>
    long AuthorId { get; }

    /// <summary>The current round's Author; null while not loaded.</summary>
    Person? Author { get; }

    /// <summary>The ids of those told of the stall that lasts; empty when there is none.</summary>
    long[] StallToldIds { get; set; }
}
