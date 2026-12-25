using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>How a review or a Decision request on a task is read: who reads it and what they may do, and the working day it is read on, which tells whether it is late, with its texts as they see them.</summary>
public readonly record struct ReviewReading(ReviewViewer Viewer, DateOnly Today, ReviewTexts Texts)
{
    /// <summary>Whether the reader keeps a draft of a Verdict on the deliverable; false for a Decision request.</summary>
    public bool HasDraft { get; init; }
}
