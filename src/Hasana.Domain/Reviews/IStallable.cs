using Hasana.Domain.People;

namespace Hasana.Domain.Reviews;

/// <summary>What can stand still until somebody else is asked, while a person asked is deactivated or is the assignee whose own work it is: a deliverable or a Decision request.</summary>
public interface IStallable
{
    /// <summary>Whether it cannot go on without a person who cannot answer now until somebody else is asked.</summary>
    bool IsStalled { get; }

    /// <summary>Whether its current round was ended without an answer.</summary>
    bool IsOver { get; }

    /// <summary>Those asked who cannot answer now, the ones it needs whatever the others answer first.</summary>
    IReadOnlyList<Staller> Stallers { get; }

    /// <summary>The id of the current round's Author.</summary>
    long AuthorId { get; }

    /// <summary>The current round's Author; null while not loaded.</summary>
    Person? Author { get; }

    /// <summary>The ids of those told that it is stalled, kept while its round is ended or its task closed; empty once it goes on.</summary>
    long[] StallToldIds { get; set; }

    /// <summary>The id of the person those with <see cref="StallToldIds" /> were told stalls it; null once it goes on.</summary>
    long? StallToldOfId { get; set; }
}
