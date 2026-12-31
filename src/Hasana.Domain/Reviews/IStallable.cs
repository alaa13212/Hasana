using Hasana.Domain.People;

namespace Hasana.Domain.Reviews;

/// <summary>What a person who cannot answer now can keep from going on, for they are deactivated or it is their own work as the assignee: a deliverable or a Decision request.</summary>
public interface IStallable
{
    /// <summary>Whether it cannot go on without a person who cannot answer now until somebody else is asked.</summary>
    bool IsStalled { get; }

    /// <summary>Whether its current round was ended without an answer.</summary>
    bool IsOver { get; }

    /// <summary>The person it cannot go on without while it is stalled.</summary>
    long StalledById { get; }

    /// <summary>Whether that person is the assignee whose own work it is, and not deactivated.</summary>
    bool IsStalledByAssignee { get; }

    /// <summary>The id of the current round's Author.</summary>
    long AuthorId { get; }

    /// <summary>The current round's Author; null while not loaded.</summary>
    Person? Author { get; }

    /// <summary>The ids of those told that it is stalled, kept while its round is ended or its task closed; empty once it goes on.</summary>
    long[] StallToldIds { get; set; }
}
