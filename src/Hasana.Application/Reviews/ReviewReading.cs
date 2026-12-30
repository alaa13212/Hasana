using Hasana.Application.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>How a review or a Decision request on a task is read: who reads it and what they may do, and the working day it is read on, which tells whether it is late, with its texts as they see them.</summary>
public readonly record struct ReviewReading(ReviewViewer Viewer, DateOnly Today, ReviewTexts Texts)
{
    /// <summary>Whether the reader keeps a draft of a Verdict on the deliverable; false for a Decision request.</summary>
    public bool HasDraft { get; init; }

    /// <summary>The Required reviewers of the project that owns the task; none for a Decision request.</summary>
    public IReadOnlyList<PersonSummary> Required { get; init; } = [];

    /// <summary>The Required reviewers, by name, whom the round that waits goes without, or whom the next one would; none for a Decision request.</summary>
    public IReadOnlyList<PersonSummary> UnableRequired { get; init; } = [];

    /// <summary>Who declined to review the current round of the deliverable; none for a Decision request.</summary>
    public IReadOnlyList<ReviewDeclineView> Declines { get; init; } = [];

    /// <summary>The leads who ask somebody else in place of a deactivated Author, by name; none when nothing on the task is stalled so.</summary>
    public IReadOnlyList<PersonSummary> StallAskers { get; init; } = [];

    /// <summary>The ids of the reviewers the next round would leave out for they can no longer review; none while a round waits.</summary>
    public IReadOnlyCollection<long> LeftOutIds { get; init; } = [];
}
