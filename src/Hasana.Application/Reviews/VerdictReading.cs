using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>How a verdict is read: the round it was given in and the texts as the reader sees them.</summary>
public readonly record struct VerdictReading(ReviewRound Round, ReviewTexts Texts);
